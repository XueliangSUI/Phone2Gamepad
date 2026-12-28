using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.WebSockets;
using System.Reflection;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.Logging;
using Phone2Gamepad.Gamepad;
using Phone2Gamepad.Protocol;

namespace Phone2Gamepad.Server;

public sealed class EmbeddedWebServer : IAsyncDisposable
{
    public const int DefaultPort = 52690;
    public const WebSocketCloseStatus HostKickedCloseStatus = (WebSocketCloseStatus)4001;

    private readonly SlotManager _slotManager;
    private readonly FileExtensionContentTypeProvider _contentTypeProvider = new();
    private readonly Assembly _resourceAssembly = typeof(EmbeddedWebServer).Assembly;
    private readonly Dictionary<string, string> _embeddedResources;
    private readonly string _physicalWwwRoot = Path.Combine(AppContext.BaseDirectory, "wwwroot");

    private WebApplication? _app;
    private CancellationTokenSource? _cts;

    public int Port { get; private set; }
    public bool IsRunning => _app is not null;

    public EmbeddedWebServer(SlotManager slotManager)
    {
        _slotManager = slotManager;
        _embeddedResources = _resourceAssembly
            .GetManifestResourceNames()
            .Where(n => n.StartsWith("wwwroot/", StringComparison.OrdinalIgnoreCase))
            .ToDictionary(
                n => n.Replace('\\', '/'),
                n => n,
                StringComparer.OrdinalIgnoreCase);
    }

    public async Task StartAsync(int preferredPort = DefaultPort)
    {
        if (_app is not null)
            return;

        Exception? lastError = null;
        for (int attempt = 0; attempt < 10; attempt++)
        {
            int candidatePort = preferredPort + attempt;
            try
            {
                await StartOnPortAsync(candidatePort);
                Port = candidatePort;
                return;
            }
            catch (Exception ex)
            {
                lastError = ex;
            }
        }

        throw new InvalidOperationException($"无法启动内置 Web 服务（端口 {preferredPort}~{preferredPort + 9} 均不可用）。", lastError);
    }

    private async Task StartOnPortAsync(int port)
    {
        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseSockets(options =>
        {
            options.NoDelay = true;
        });
        builder.WebHost.UseKestrel(options =>
        {
            options.Listen(IPAddress.Any, port);
        });

        var app = builder.Build();
        app.UseWebSockets(new WebSocketOptions
        {
            KeepAliveInterval = TimeSpan.FromSeconds(10)
        });

        app.Run(async context =>
        {
            if (context.Request.Path.Equals("/ws", StringComparison.OrdinalIgnoreCase))
            {
                await HandleWebSocketAsync(context);
                return;
            }

            await ServeStaticAssetAsync(context);
        });

        _cts = new CancellationTokenSource();
        await app.StartAsync(_cts.Token);
        _app = app;
    }

    private async Task ServeStaticAssetAsync(HttpContext context)
    {
        string path = context.Request.Path.Value ?? "/";
        if (string.IsNullOrEmpty(path) || path == "/")
            path = "/index.html";

        string relativePath = path.TrimStart('/').Replace('\\', '/');
        if (relativePath.Contains("..", StringComparison.Ordinal))
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }

        if (!_contentTypeProvider.TryGetContentType(relativePath, out string? contentType))
        {
            contentType = relativePath.EndsWith(".json", StringComparison.OrdinalIgnoreCase)
                ? "application/manifest+json; charset=utf-8"
                : "application/octet-stream";
        }
        else if (contentType.StartsWith("text/", StringComparison.OrdinalIgnoreCase) ||
                 contentType.Contains("javascript", StringComparison.OrdinalIgnoreCase))
        {
            contentType += "; charset=utf-8";
        }

        context.Response.Headers.CacheControl = "no-cache";

        string physicalPath = Path.Combine(_physicalWwwRoot, relativePath.Replace('/', Path.DirectorySeparatorChar));
        if (File.Exists(physicalPath))
        {
            context.Response.ContentType = contentType;
            await context.Response.SendFileAsync(physicalPath);
            return;
        }

        string lookupKey = $"wwwroot/{relativePath}";
        if (!_embeddedResources.TryGetValue(lookupKey, out string? actualResourceName))
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            await context.Response.WriteAsync("Not Found");
            return;
        }

        await using Stream? stream = _resourceAssembly.GetManifestResourceStream(actualResourceName);
        if (stream is null)
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            await context.Response.WriteAsync("Not Found");
            return;
        }

        context.Response.ContentType = contentType;
        await stream.CopyToAsync(context.Response.Body);
    }

    private async Task HandleWebSocketAsync(HttpContext context)
    {
        if (!context.WebSockets.IsWebSocketRequest)
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }

        string clientId = context.Request.Query["id"].ToString();
        if (string.IsNullOrWhiteSpace(clientId))
            clientId = Guid.NewGuid().ToString("N")[..12];

        string deviceName = context.Request.Query["name"].ToString();
        if (string.IsNullOrWhiteSpace(deviceName))
            deviceName = "手机手柄";
        else if (deviceName.Length > 32)
            deviceName = deviceName[..32];

        using WebSocket socket = await context.WebSockets.AcceptWebSocketAsync();
        using var sendLock = new SemaphoreSlim(1, 1);
        using var sessionCts = CancellationTokenSource.CreateLinkedTokenSource(
            context.RequestAborted,
            _cts?.Token ?? CancellationToken.None);

        var sessionEnded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int disconnectedByServer = 0;
        WebRtcSession? webRtc = null;

        async Task SendWsSafeAsync(byte[] payload, WebSocketMessageType msgType)
        {
            if (socket.State != WebSocketState.Open) return;
            try
            {
                await sendLock.WaitAsync(sessionCts.Token);
                try
                {
                    if (socket.State == WebSocketState.Open)
                    {
                        await socket.SendAsync(payload, msgType, endOfMessage: true, sessionCts.Token);
                    }
                }
                finally
                {
                    sendLock.Release();
                }
            }
            catch
            {
                // Ignore transient send errors
            }
        }

        Task SendTextSafeAsync(string json) =>
            SendWsSafeAsync(Encoding.UTF8.GetBytes(json), WebSocketMessageType.Text);

        Task SendBinaryPreferredAsync(byte[] payload)
        {
            // Prefer unreliable/unordered UDP DataChannel when open for ultra-low jitter
            if (webRtc is not null && webRtc.TrySend(payload))
                return Task.CompletedTask;

            return SendWsSafeAsync(payload, WebSocketMessageType.Binary);
        }

        void OnRumble(byte largeMotor, byte smallMotor)
        {
            var payload = new byte[ProtocolCodec.RumbleFrameSize];
            ProtocolCodec.WriteRumbleFrame(largeMotor, smallMotor, payload);
            _ = SendBinaryPreferredAsync(payload);
        }

        async Task DisconnectAsync()
        {
            Interlocked.Exchange(ref disconnectedByServer, 1);
            try
            {
                if (socket.State == WebSocketState.Open)
                {
                    using var closeTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(1));
                    bool lockTaken = false;
                    try
                    {
                        lockTaken = await sendLock.WaitAsync(TimeSpan.FromMilliseconds(300), closeTimeout.Token);
                        if (socket.State == WebSocketState.Open)
                        {
                            await socket.CloseOutputAsync(
                                HostKickedCloseStatus,
                                "Disconnected by host",
                                closeTimeout.Token);
                        }
                    }
                    finally
                    {
                        if (lockTaken)
                            sendLock.Release();
                    }

                    // Allow the client to receive the close frame cleanly before aborting ReceiveAsync
                    try
                    {
                        await sessionEnded.Task.WaitAsync(TimeSpan.FromMilliseconds(300));
                        return;
                    }
                    catch (TimeoutException)
                    {
                        // Client did not echo close in time; fall through to force cancel
                    }
                }
            }
            catch
            {
                // Ignore
            }

            try { sessionCts.Cancel(); } catch { /* ignore */ }
        }

        if (!_slotManager.TryAcquireSlot(clientId, deviceName, OnRumble, DisconnectAsync, out _))
        {
            await socket.CloseAsync(
                WebSocketCloseStatus.PolicyViolation,
                "All 4 gamepad slots are full or ViGEmBus driver is unavailable.",
                CancellationToken.None);
            return;
        }

        Task pingTask = RunPingLoopAsync(SendBinaryPreferredAsync, sessionCts.Token);

        var buffer = new byte[4096];
        using var textAccumulator = new MemoryStream();
        try
        {
            while (socket.State == WebSocketState.Open && !sessionCts.IsCancellationRequested)
            {
                WebSocketReceiveResult result = await socket.ReceiveAsync(buffer, sessionCts.Token);
                if (result.MessageType == WebSocketMessageType.Close)
                {
                    if (socket.State == WebSocketState.CloseReceived)
                    {
                        await socket.CloseOutputAsync(
                            WebSocketCloseStatus.NormalClosure,
                            "Closed",
                            CancellationToken.None);
                    }
                    break;
                }

                if (result.MessageType == WebSocketMessageType.Text)
                {
                    textAccumulator.Write(buffer, 0, result.Count);
                    if (result.EndOfMessage)
                    {
                        string json = Encoding.UTF8.GetString(textAccumulator.GetBuffer(), 0, (int)textAccumulator.Length);
                        textAccumulator.SetLength(0);
                        webRtc = await HandleSignalingMessageAsync(clientId, json, webRtc, SendTextSafeAsync);
                    }
                    continue;
                }

                if (result.MessageType != WebSocketMessageType.Binary || !result.EndOfMessage)
                    continue;

                ProcessBinaryFrame(clientId, buffer.AsSpan(0, result.Count));
            }
        }
        catch (OperationCanceledException)
        {
            // Normal teardown
        }
        catch (WebSocketException)
        {
            // Client dropped connection
        }
        finally
        {
            sessionCts.Cancel();
            try { await pingTask; } catch { /* ignore */ }
            webRtc?.Dispose();
            if (Volatile.Read(ref disconnectedByServer) == 0)
                _slotManager.ReleaseClient(clientId);
            sessionEnded.TrySetResult();
        }
    }

    private async Task<WebRtcSession?> HandleSignalingMessageAsync(
        string clientId,
        string json,
        WebRtcSession? current,
        Func<string, Task> sendTextSafeAsync)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("type", out var typeProp))
                return current;

            string? type = typeProp.GetString();
            if (type == "offer" && doc.RootElement.TryGetProperty("sdp", out var sdpProp))
            {
                string? offerSdp = sdpProp.GetString();
                if (string.IsNullOrWhiteSpace(offerSdp))
                    return current;

                current?.Dispose();
                var session = new WebRtcSession(sendTextSafeAsync);
                session.BinaryMessageReceived += data => ProcessBinaryFrame(clientId, data);
                session.DataChannelStateChanged += isOpen =>
                    _slotManager.UpdateTransportModeForClient(clientId, isOpen ? "UDP" : "WS");

                await session.HandleOfferAsync(offerSdp);
                return session;
            }

            if (type == "candidate" && current is not null &&
                doc.RootElement.TryGetProperty("candidate", out var candProp))
            {
                string? cand = candProp.GetString();
                string? sdpMid = doc.RootElement.TryGetProperty("sdpMid", out var midProp) ? midProp.GetString() : "0";
                ushort mLine = doc.RootElement.TryGetProperty("sdpMLineIndex", out var idxProp) && idxProp.TryGetUInt16(out ushort v) ? v : (ushort)0;
                if (!string.IsNullOrWhiteSpace(cand))
                {
                    current.AddIceCandidate(cand, sdpMid, mLine);
                }
            }
        }
        catch
        {
            // Ignore malformed signaling; WebSocket remains active
        }

        return current;
    }

    private void ProcessBinaryFrame(string clientId, ReadOnlySpan<byte> frame)
    {
        if (frame.Length == ProtocolCodec.InputFrameSize &&
            ProtocolCodec.TryParseInputFrame(frame, out GamepadState state))
        {
            _slotManager.UpdateInputForClient(clientId, state);
        }
        else if (frame.Length == ProtocolCodec.PingFrameSize &&
                 ProtocolCodec.TryParsePongFrame(frame, out long sentTimestamp))
        {
            double elapsedMs = (Stopwatch.GetTimestamp() - sentTimestamp) * 1000.0 / Stopwatch.Frequency;
            int rtt = (int)Math.Clamp(Math.Round(elapsedMs), 0, 9999);
            _slotManager.UpdatePingForClient(clientId, rtt);
        }
    }

    private static async Task RunPingLoopAsync(Func<byte[], Task> sendBinaryAsync, CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
        try
        {
            var initPing = new byte[ProtocolCodec.PingFrameSize];
            ProtocolCodec.WritePingFrame(Stopwatch.GetTimestamp(), initPing);
            await sendBinaryAsync(initPing);

            while (await timer.WaitForNextTickAsync(ct))
            {
                var ping = new byte[ProtocolCodec.PingFrameSize];
                ProtocolCodec.WritePingFrame(Stopwatch.GetTimestamp(), ping);
                await sendBinaryAsync(ping);
            }
        }
        catch (OperationCanceledException)
        {
            // Normal shutdown
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_cts is not null)
        {
            _cts.Cancel();
            _cts.Dispose();
            _cts = null;
        }

        if (_app is not null)
        {
            try
            {
                await _app.StopAsync();
                await _app.DisposeAsync();
            }
            catch
            {
                // Ignore shutdown errors
            }
            _app = null;
        }
    }
}
