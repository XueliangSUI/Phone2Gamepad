using Phone2Gamepad.Server;
using SIPSorcery.Net;
using Xunit;

namespace Phone2Gamepad.Tests;

public class WebRtcSessionTests
{
    [Fact]
    public async Task PeerToPeer_LocalDataChannel_OpensAndTransfers12ByteFrameOverUdp()
    {
        string? serverAnswerSdp = null;
        var serverCandidates = new List<(string Candidate, string? SdpMid, ushort MLine)>();
        var receivedOnServer = new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        var serverOpen = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        using var serverSession = new WebRtcSession(json =>
        {
            using var doc = System.Text.Json.JsonDocument.Parse(json);
            var root = doc.RootElement;
            string? type = root.GetProperty("type").GetString();
            if (type == "answer")
            {
                serverAnswerSdp = root.GetProperty("sdp").GetString();
            }
            else if (type == "candidate")
            {
                serverCandidates.Add((
                    root.GetProperty("candidate").GetString() ?? string.Empty,
                    root.GetProperty("sdpMid").GetString(),
                    root.GetProperty("sdpMLineIndex").GetUInt16()));
            }
            return Task.CompletedTask;
        });

        serverSession.BinaryMessageReceived += data => receivedOnServer.TrySetResult(data);
        serverSession.DataChannelStateChanged += open =>
        {
            if (open) serverOpen.TrySetResult(true);
        };

        // Simulate browser peer creating unreliable/unordered DataChannel
        using var clientPc = new RTCPeerConnection(new RTCConfiguration { iceServers = [] });
        var clientOpen = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var dc = await clientPc.createDataChannel("gamepad", new RTCDataChannelInit
        {
            ordered = false,
            maxRetransmits = 0
        });
        dc.onopen += () => clientOpen.TrySetResult(true);

        clientPc.onicecandidate += cand =>
        {
            if (cand is not null && !string.IsNullOrWhiteSpace(cand.candidate))
                serverSession.AddIceCandidate(cand.candidate, cand.sdpMid, cand.sdpMLineIndex);
        };

        var offer = clientPc.createOffer(null);
        await clientPc.setLocalDescription(offer);
        await serverSession.HandleOfferAsync(offer.sdp);

        Assert.False(string.IsNullOrWhiteSpace(serverAnswerSdp));
        clientPc.setRemoteDescription(new RTCSessionDescriptionInit
        {
            type = RTCSdpType.answer,
            sdp = serverAnswerSdp
        });

        foreach (var c in serverCandidates)
        {
            clientPc.addIceCandidate(new RTCIceCandidateInit
            {
                candidate = c.Candidate,
                sdpMid = c.SdpMid,
                sdpMLineIndex = c.MLine
            });
        }

        // Wait for UDP DataChannel to open on both ends
        await Task.WhenAll(clientOpen.Task, serverOpen.Task).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(serverSession.IsDataChannelOpen);

        // Send a 12-byte gamepad frame over UDP DataChannel
        byte[] frame = [0x00, 0x10, 255, 0, 0x10, 0x27, 0, 0, 0, 0, 0, 0];
        dc.send(frame);

        byte[] received = await receivedOnServer.Task.WaitAsync(TimeSpan.FromSeconds(3));
        Assert.Equal(frame, received);
    }
}
