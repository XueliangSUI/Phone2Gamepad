using System.Text.Json;
using SIPSorcery.Net;

namespace Phone2Gamepad.Server;

/// <summary>
/// Manages a LAN-only WebRTC PeerConnection and unreliable/unordered UDP DataChannel
/// for a connected phone client. Eliminates TCP head-of-line blocking on Wi-Fi/Hotspot.
/// </summary>
public sealed class WebRtcSession : IDisposable
{
    private readonly RTCPeerConnection _pc;
    private readonly Func<string, Task> _sendSignalingJsonAsync;
    private RTCDataChannel? _dataChannel;
    private bool _disposed;

    public bool IsDataChannelOpen => _dataChannel?.readyState == RTCDataChannelState.open;

    public event Action<byte[]>? BinaryMessageReceived;
    public event Action<bool>? DataChannelStateChanged;

    public WebRtcSession(Func<string, Task> sendSignalingJsonAsync)
    {
        _sendSignalingJsonAsync = sendSignalingJsonAsync;

        var config = new RTCConfiguration
        {
            iceServers = []
        };

        _pc = new RTCPeerConnection(config);

        _pc.onicecandidate += cand =>
        {
            if (_disposed || cand is null || string.IsNullOrWhiteSpace(cand.candidate)) return;
            string candStr = cand.candidate.StartsWith("candidate:", StringComparison.OrdinalIgnoreCase)
                ? cand.candidate
                : $"candidate:{cand.candidate}";
            string payload = JsonSerializer.Serialize(new
            {
                type = "candidate",
                candidate = candStr,
                sdpMid = cand.sdpMid ?? "0",
                sdpMLineIndex = cand.sdpMLineIndex
            });
            _ = _sendSignalingJsonAsync(payload);
        };

        _pc.ondatachannel += dc =>
        {
            if (_disposed) return;
            _dataChannel = dc;

            dc.onopen += () =>
            {
                if (!_disposed) DataChannelStateChanged?.Invoke(true);
            };

            dc.onclose += () =>
            {
                if (!_disposed) DataChannelStateChanged?.Invoke(false);
            };

            dc.onmessage += (_, _, data) =>
            {
                if (!_disposed && data is { Length: > 0 })
                {
                    BinaryMessageReceived?.Invoke(data);
                }
            };

            if (dc.readyState == RTCDataChannelState.open)
            {
                DataChannelStateChanged?.Invoke(true);
            }
        };
    }

    public async Task HandleOfferAsync(string offerSdp)
    {
        if (_disposed) return;
        var result = _pc.setRemoteDescription(new RTCSessionDescriptionInit
        {
            type = RTCSdpType.offer,
            sdp = offerSdp
        });

        if (result != SetDescriptionResultEnum.OK)
            return;

        var answer = _pc.createAnswer(null);
        await _pc.setLocalDescription(answer);

        string payload = JsonSerializer.Serialize(new
        {
            type = "answer",
            sdp = answer.sdp
        });
        await _sendSignalingJsonAsync(payload);
    }

    public void AddIceCandidate(string candidate, string? sdpMid, ushort sdpMLineIndex)
    {
        if (_disposed || string.IsNullOrWhiteSpace(candidate)) return;
        try
        {
            _pc.addIceCandidate(new RTCIceCandidateInit
            {
                candidate = candidate,
                sdpMid = sdpMid ?? "0",
                sdpMLineIndex = sdpMLineIndex
            });
        }
        catch
        {
            // Ignore malformed or unsupported candidate types (e.g. mDNS / IPv6)
        }
    }

    public bool TrySend(byte[] payload)
    {
        var dc = _dataChannel;
        if (_disposed || dc is null || dc.readyState != RTCDataChannelState.open)
            return false;

        try
        {
            dc.send(payload);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try { _dataChannel?.close(); } catch { /* ignore */ }
        try { _pc.close(); } catch { /* ignore */ }
        try { _pc.Dispose(); } catch { /* ignore */ }
    }
}
