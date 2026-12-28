using System.Net;
using System.Net.Http;
using System.Net.WebSockets;
using Phone2Gamepad.Gamepad;
using Phone2Gamepad.Protocol;
using Phone2Gamepad.Server;
using Xunit;

namespace Phone2Gamepad.Tests;

public class EmbeddedWebServerTests
{
    private sealed class MockGamepad : IVirtualGamepad
    {
        public bool IsConnected { get; private set; }
        public GamepadState LastState { get; private set; } = GamepadState.Neutral;
        public event Action<byte, byte>? VibrationReceived;
        public void Connect() => IsConnected = true;
        public void Disconnect() => IsConnected = false;
        public void SubmitState(in GamepadState state) => LastState = state;
        public void ResetAllInputs() => LastState = GamepadState.Neutral;
        public void TriggerRumble(byte large, byte small) => VibrationReceived?.Invoke(large, small);
        public void Dispose() => IsConnected = false;
    }

    private sealed class MockFactory : IVirtualGamepadFactory
    {
        public bool IsDriverAvailable => true;
        public string? DriverError => null;
        public bool TryInitializeDriver() => true;
        public List<MockGamepad> Created { get; } = [];
        public IVirtualGamepad CreateGamepad()
        {
            var gp = new MockGamepad();
            Created.Add(gp);
            return gp;
        }
        public void Dispose() { }
    }

    [Fact]
    public async Task ServesIndexAndAllStaticAssets_FromEmbeddedResources()
    {
        using var factory = new MockFactory();
        using var slots = new SlotManager(factory, startWatchdogLoop: false);
        await using var server = new EmbeddedWebServer(slots);

        await server.StartAsync(54810);

        using var http = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{server.Port}") };

        string[] paths =
        [
            "/",
            "/index.html",
            "/manifest.json",
            "/icon-192.png",
            "/icon-512.png",
            "/css/style.css",
            "/js/i18n.js",
            "/js/haptics.js",
            "/js/protocol.js",
            "/js/wakelock.js",
            "/js/layout-editor.js",
            "/js/touch-engine.js",
            "/js/app.js",
        ];

        foreach (string path in paths)
        {
            using var resp = await http.GetAsync(path);
            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
            string body = await resp.Content.ReadAsStringAsync();
            Assert.False(string.IsNullOrWhiteSpace(body), $"Empty body for {path}");
        }
    }

    [Fact]
    public async Task WebSocket_StreamsInputAndRumbleEndToEnd()
    {
        using var factory = new MockFactory();
        using var slots = new SlotManager(factory, startWatchdogLoop: false);
        await using var server = new EmbeddedWebServer(slots);

        await server.StartAsync(54830);

        using var ws = new ClientWebSocket();
        await ws.ConnectAsync(new Uri($"ws://127.0.0.1:{server.Port}/ws?id=phone1&name=Pixel"), CancellationToken.None);

        // Send a 12-byte input frame
        var expected = new GamepadState(GamepadButtons.A | GamepadButtons.RightShoulder, 200, 255, 16000, -16000, 0, 32767);
        byte[] tx = new byte[ProtocolCodec.InputFrameSize];
        ProtocolCodec.WriteInputFrame(expected, tx);
        await ws.SendAsync(tx, WebSocketMessageType.Binary, true, CancellationToken.None);

        // Wait briefly for server to process
        for (int i = 0; i < 20 && factory.Created[0].LastState != expected; i++)
            await Task.Delay(15);

        Assert.Equal(expected, factory.Created[0].LastState);

        // Trigger rumble from PC and verify client receives 2-byte rumble frame (ignoring initial 9-byte ping)
        factory.Created[0].TriggerRumble(180, 90);
        byte[] rx = new byte[32];
        bool gotRumble = false;
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        while (!gotRumble)
        {
            var res = await ws.ReceiveAsync(rx, timeout.Token);
            if (res.Count == ProtocolCodec.RumbleFrameSize)
            {
                Assert.Equal(180, rx[0]);
                Assert.Equal(90, rx[1]);
                gotRumble = true;
            }
        }

        await ws.CloseAsync(WebSocketCloseStatus.NormalClosure, "done", CancellationToken.None);
    }

    [Fact]
    public async Task WebSocket_KickSlot_SendsHostKickedCloseStatusAndAllowsReconnect()
    {
        using var factory = new MockFactory();
        using var slots = new SlotManager(factory, startWatchdogLoop: false);
        await using var server = new EmbeddedWebServer(slots);

        await server.StartAsync(54850);

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        using var ws1 = new ClientWebSocket();
        await ws1.ConnectAsync(new Uri($"ws://127.0.0.1:{server.Port}/ws?id=phone-kick&name=Pixel"), timeout.Token);

        for (int i = 0; i < 20 && !slots.GetSnapshots()[0].IsConnected; i++)
            await Task.Delay(15, timeout.Token);
        Assert.True(slots.GetSnapshots()[0].IsConnected);

        var receiveCloseTask = Task.Run(async () =>
        {
            byte[] rx = new byte[64];
            while (true)
            {
                var res = await ws1.ReceiveAsync(rx, timeout.Token);
                if (res.MessageType == WebSocketMessageType.Close)
                {
                    if (ws1.State == WebSocketState.CloseReceived)
                        await ws1.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "ack", timeout.Token);
                    return res;
                }
            }
        });

        await slots.KickSlotAsync(0);
        var closeRes = await receiveCloseTask;

        Assert.Equal(WebSocketMessageType.Close, closeRes.MessageType);
        Assert.Equal(EmbeddedWebServer.HostKickedCloseStatus, closeRes.CloseStatus);
        Assert.Equal("Disconnected by host", closeRes.CloseStatusDescription);
        Assert.False(slots.GetSnapshots()[0].IsConnected);

        // Reconnecting manually with the same clientId should acquire the slot cleanly
        using var ws2 = new ClientWebSocket();
        await ws2.ConnectAsync(new Uri($"ws://127.0.0.1:{server.Port}/ws?id=phone-kick&name=Pixel"), timeout.Token);

        var expected = new GamepadState(GamepadButtons.B, 0, 255, 0, 0, 0, 0);
        byte[] tx = new byte[ProtocolCodec.InputFrameSize];
        ProtocolCodec.WriteInputFrame(expected, tx);
        await ws2.SendAsync(tx, WebSocketMessageType.Binary, true, timeout.Token);

        for (int i = 0; i < 20 && factory.Created[^1].LastState != expected; i++)
            await Task.Delay(15, timeout.Token);

        Assert.True(slots.GetSnapshots()[0].IsConnected);
        Assert.Equal(expected, factory.Created[^1].LastState);

        await ws2.CloseAsync(WebSocketCloseStatus.NormalClosure, "done", timeout.Token);
    }
}
