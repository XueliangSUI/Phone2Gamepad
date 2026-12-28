using Phone2Gamepad.Protocol;

namespace Phone2Gamepad.Gamepad;

public sealed record SlotSnapshot(
    int SlotIndex,
    bool IsConnected,
    string? ClientId,
    string DeviceName,
    int PingMs,
    bool IsWatchdogIdle,
    string TransportMode = "WS");

/// <summary>
/// Manages up to 4 virtual Xbox 360 gamepad slots (P1..P4) with clientId affinity,
/// slot swapping, kicking, vibration forwarding, and a 500ms dead-man watchdog.
/// </summary>
public sealed class SlotManager : IDisposable
{
    public const int MaxSlots = 4;
    public static readonly TimeSpan WatchdogTimeout = TimeSpan.FromMilliseconds(500);

    private readonly IVirtualGamepadFactory _factory;
    private readonly SlotEntry[] _slots = new SlotEntry[MaxSlots];
    private readonly Dictionary<string, int> _lastSlotByClientId = new(StringComparer.Ordinal);
    private readonly object _sync = new();
    private readonly CancellationTokenSource _watchdogCts = new();
    private readonly Task _watchdogTask;
    private bool _disposed;

    public event Action? SlotsChanged;

    public SlotManager(IVirtualGamepadFactory factory, bool startWatchdogLoop = true)
    {
        _factory = factory;
        for (int i = 0; i < MaxSlots; i++)
        {
            _slots[i] = new SlotEntry(i);
        }

        _watchdogTask = startWatchdogLoop
            ? Task.Run(() => RunWatchdogLoopAsync(_watchdogCts.Token))
            : Task.CompletedTask;
    }

    public bool TryAcquireSlot(
        string clientId,
        string deviceName,
        Action<byte, byte> sendRumble,
        Func<Task> disconnectClient,
        out int slotIndex)
    {
        Func<Task>? previousDisconnect = null;

        lock (_sync)
        {
            if (_disposed || !_factory.IsDriverAvailable)
            {
                slotIndex = -1;
                return false;
            }

            // 1. Check if this clientId already occupies a slot (reconnect before old socket closed)
            int existing = FindSlotByClientIdLocked(clientId);
            if (existing >= 0)
            {
                previousDisconnect = _slots[existing].DisconnectClient;
                ReplaceSessionInSlotLocked(existing, clientId, deviceName, sendRumble, disconnectClient);
                slotIndex = existing;
            }
            else
            {
                // 2. Prefer previous slot for this clientId if currently free
                int target = -1;
                if (_lastSlotByClientId.TryGetValue(clientId, out int preferred) &&
                    preferred is >= 0 and < MaxSlots &&
                    !_slots[preferred].IsOccupied)
                {
                    target = preferred;
                }
                else
                {
                    for (int i = 0; i < MaxSlots; i++)
                    {
                        if (!_slots[i].IsOccupied)
                        {
                            target = i;
                            break;
                        }
                    }
                }

                if (target < 0)
                {
                    slotIndex = -1;
                    return false;
                }

                var gamepad = _factory.CreateGamepad();
                var entry = _slots[target];
                entry.Gamepad = gamepad;
                entry.RumbleHandler = (large, small) => entry.SendRumble?.Invoke(large, small);
                gamepad.VibrationReceived += entry.RumbleHandler;
                gamepad.Connect();

                entry.ClientId = clientId;
                entry.DeviceName = string.IsNullOrWhiteSpace(deviceName) ? "手机手柄" : deviceName.Trim();
                entry.SendRumble = sendRumble;
                entry.DisconnectClient = disconnectClient;
                entry.PingMs = 0;
                entry.LastPacketUtc = DateTimeOffset.UtcNow;
                entry.IsWatchdogIdle = false;

                _lastSlotByClientId[clientId] = target;
                slotIndex = target;
            }
        }

        if (previousDisconnect is not null)
        {
            _ = Task.Run(async () =>
            {
                try { await previousDisconnect(); } catch { /* ignore */ }
            });
        }

        SlotsChanged?.Invoke();
        return true;
    }

    public void UpdateInputForClient(string clientId, in GamepadState state, DateTimeOffset? nowUtc = null)
    {
        bool idleChanged = false;
        lock (_sync)
        {
            int slotIndex = FindSlotByClientIdLocked(clientId);
            if (slotIndex < 0) return;

            var now = nowUtc ?? DateTimeOffset.UtcNow;
            var entry = _slots[slotIndex];
            entry.LastPacketUtc = now;
            if (entry.IsWatchdogIdle)
            {
                entry.IsWatchdogIdle = false;
                idleChanged = true;
            }

            var effective = entry.PulseGuard.ProcessInput(state, now.ToUnixTimeMilliseconds());
            entry.Gamepad?.SubmitState(effective);
        }

        if (idleChanged)
            SlotsChanged?.Invoke();
    }

    public void UpdatePingForClient(string clientId, int pingMs)
    {
        bool updated = false;
        lock (_sync)
        {
            int slotIndex = FindSlotByClientIdLocked(clientId);
            if (slotIndex < 0) return;

            _slots[slotIndex].PingMs = Math.Clamp(pingMs, 0, 9999);
            updated = true;
        }

        if (updated)
            SlotsChanged?.Invoke();
    }

    public void UpdateTransportModeForClient(string clientId, string transportMode)
    {
        bool updated = false;
        lock (_sync)
        {
            int slotIndex = FindSlotByClientIdLocked(clientId);
            if (slotIndex < 0) return;

            if (!string.Equals(_slots[slotIndex].TransportMode, transportMode, StringComparison.Ordinal))
            {
                _slots[slotIndex].TransportMode = transportMode;
                updated = true;
            }
        }

        if (updated)
            SlotsChanged?.Invoke();
    }

    public void ReleaseClient(string clientId)
    {
        bool released = false;
        lock (_sync)
        {
            int slotIndex = FindSlotByClientIdLocked(clientId);
            if (slotIndex < 0) return;

            ClearSlotLocked(_slots[slotIndex]);
            released = true;
        }

        if (released)
            SlotsChanged?.Invoke();
    }

    public void UpdateInput(int slotIndex, string clientId, in GamepadState state, DateTimeOffset? nowUtc = null)
    {
        bool idleChanged = false;
        lock (_sync)
        {
            if (slotIndex is < 0 or >= MaxSlots) return;
            var entry = _slots[slotIndex];
            if (!entry.IsOccupied || !string.Equals(entry.ClientId, clientId, StringComparison.Ordinal))
                return;

            var now = nowUtc ?? DateTimeOffset.UtcNow;
            entry.LastPacketUtc = now;
            if (entry.IsWatchdogIdle)
            {
                entry.IsWatchdogIdle = false;
                idleChanged = true;
            }

            var effective = entry.PulseGuard.ProcessInput(state, now.ToUnixTimeMilliseconds());
            entry.Gamepad?.SubmitState(effective);
        }

        if (idleChanged)
            SlotsChanged?.Invoke();
    }

    public void UpdatePing(int slotIndex, string clientId, int pingMs)
    {
        lock (_sync)
        {
            if (slotIndex is < 0 or >= MaxSlots) return;
            var entry = _slots[slotIndex];
            if (!entry.IsOccupied || !string.Equals(entry.ClientId, clientId, StringComparison.Ordinal))
                return;

            entry.PingMs = Math.Clamp(pingMs, 0, 9999);
        }

        SlotsChanged?.Invoke();
    }

    public void ReleaseSlot(int slotIndex, string clientId)
    {
        bool released = false;
        lock (_sync)
        {
            if (slotIndex is < 0 or >= MaxSlots) return;
            var entry = _slots[slotIndex];
            if (!entry.IsOccupied || !string.Equals(entry.ClientId, clientId, StringComparison.Ordinal))
                return;

            ClearSlotLocked(entry);
            released = true;
        }

        if (released)
            SlotsChanged?.Invoke();
    }

    public async Task KickSlotAsync(int slotIndex)
    {
        Func<Task>? disconnect = null;
        lock (_sync)
        {
            if (slotIndex is < 0 or >= MaxSlots) return;
            var entry = _slots[slotIndex];
            if (!entry.IsOccupied) return;

            disconnect = entry.DisconnectClient;
            ClearSlotLocked(entry);
        }

        SlotsChanged?.Invoke();

        if (disconnect is not null)
        {
            try { await disconnect(); } catch { /* ignore */ }
        }
    }

    /// <summary>
    /// Swaps the active client bindings between two slots so players can quickly swap P1/P2.
    /// </summary>
    public bool SwapSlots(int slotA, int slotB)
    {
        if (slotA == slotB || slotA is < 0 or >= MaxSlots || slotB is < 0 or >= MaxSlots)
            return false;

        lock (_sync)
        {
            var a = _slots[slotA];
            var b = _slots[slotB];
            if (!a.IsOccupied && !b.IsOccupied)
                return false;

            // Reset inputs before swapping to prevent stuck keys
            a.PulseGuard.Reset();
            b.PulseGuard.Reset();
            a.Gamepad?.ResetAllInputs();
            b.Gamepad?.ResetAllInputs();

            // Swap client metadata & callbacks; ensure virtual gamepads exist for occupied targets
            (a.ClientId, b.ClientId) = (b.ClientId, a.ClientId);
            (a.DeviceName, b.DeviceName) = (b.DeviceName, a.DeviceName);
            (a.SendRumble, b.SendRumble) = (b.SendRumble, a.SendRumble);
            (a.DisconnectClient, b.DisconnectClient) = (b.DisconnectClient, a.DisconnectClient);
            (a.PingMs, b.PingMs) = (b.PingMs, a.PingMs);
            (a.LastPacketUtc, b.LastPacketUtc) = (b.LastPacketUtc, a.LastPacketUtc);
            (a.IsWatchdogIdle, b.IsWatchdogIdle) = (b.IsWatchdogIdle, a.IsWatchdogIdle);
            (a.TransportMode, b.TransportMode) = (b.TransportMode, a.TransportMode);

            EnsureGamepadMatchesOccupancyLocked(a);
            EnsureGamepadMatchesOccupancyLocked(b);

            if (a.ClientId is not null) _lastSlotByClientId[a.ClientId] = slotA;
            if (b.ClientId is not null) _lastSlotByClientId[b.ClientId] = slotB;
        }

        SlotsChanged?.Invoke();
        return true;
    }

    public int FindSlotForClient(string clientId)
    {
        lock (_sync)
        {
            return FindSlotByClientIdLocked(clientId);
        }
    }

    public SlotSnapshot[] GetSnapshots()
    {
        lock (_sync)
        {
            var result = new SlotSnapshot[MaxSlots];
            for (int i = 0; i < MaxSlots; i++)
            {
                var s = _slots[i];
                result[i] = new SlotSnapshot(
                    i,
                    s.IsOccupied,
                    s.ClientId,
                    s.DeviceName,
                    s.PingMs,
                    s.IsWatchdogIdle,
                    s.TransportMode);
            }
            return result;
        }
    }

    public void CheckWatchdog(DateTimeOffset nowUtc)
    {
        bool changed = false;
        long nowMs = nowUtc.ToUnixTimeMilliseconds();
        lock (_sync)
        {
            if (_disposed) return;

            for (int i = 0; i < MaxSlots; i++)
            {
                var entry = _slots[i];
                if (!entry.IsOccupied)
                    continue;

                if (!entry.IsWatchdogIdle && nowUtc - entry.LastPacketUtc >= WatchdogTimeout)
                {
                    entry.PulseGuard.Reset();
                    entry.Gamepad?.ResetAllInputs();
                    entry.IsWatchdogIdle = true;
                    changed = true;
                    continue;
                }

                if (!entry.IsWatchdogIdle && entry.PulseGuard.TryFlushPending(nowMs, out var releasedState))
                {
                    entry.Gamepad?.SubmitState(releasedState);
                }
            }
        }

        if (changed)
            SlotsChanged?.Invoke();
    }

    private async Task RunWatchdogLoopAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(15));
        try
        {
            while (await timer.WaitForNextTickAsync(ct))
            {
                CheckWatchdog(DateTimeOffset.UtcNow);
            }
        }
        catch (OperationCanceledException)
        {
            // Normal shutdown
        }
    }

    private int FindSlotByClientIdLocked(string clientId)
    {
        for (int i = 0; i < MaxSlots; i++)
        {
            if (_slots[i].IsOccupied && string.Equals(_slots[i].ClientId, clientId, StringComparison.Ordinal))
                return i;
        }
        return -1;
    }

    private void ReplaceSessionInSlotLocked(
        int slotIndex,
        string clientId,
        string deviceName,
        Action<byte, byte> sendRumble,
        Func<Task> disconnectClient)
    {
        var entry = _slots[slotIndex];
        entry.Gamepad?.ResetAllInputs();
        entry.ClientId = clientId;
        entry.DeviceName = string.IsNullOrWhiteSpace(deviceName) ? "手机手柄" : deviceName.Trim();
        entry.SendRumble = sendRumble;
        entry.DisconnectClient = disconnectClient;
        entry.LastPacketUtc = DateTimeOffset.UtcNow;
        entry.IsWatchdogIdle = false;
        _lastSlotByClientId[clientId] = slotIndex;
    }

    private void EnsureGamepadMatchesOccupancyLocked(SlotEntry entry)
    {
        if (entry.IsOccupied && entry.Gamepad is null)
        {
            var gamepad = _factory.CreateGamepad();
            entry.Gamepad = gamepad;
            entry.RumbleHandler = (large, small) => entry.SendRumble?.Invoke(large, small);
            gamepad.VibrationReceived += entry.RumbleHandler;
            gamepad.Connect();
        }
        else if (!entry.IsOccupied && entry.Gamepad is not null)
        {
            if (entry.RumbleHandler is not null)
                entry.Gamepad.VibrationReceived -= entry.RumbleHandler;
            entry.Gamepad.ResetAllInputs();
            entry.Gamepad.Disconnect();
            entry.Gamepad.Dispose();
            entry.Gamepad = null;
            entry.RumbleHandler = null;
        }
    }

    private static void ClearSlotLocked(SlotEntry entry)
    {
        entry.PulseGuard.Reset();
        if (entry.Gamepad is not null)
        {
            if (entry.RumbleHandler is not null)
                entry.Gamepad.VibrationReceived -= entry.RumbleHandler;
            entry.Gamepad.ResetAllInputs();
            entry.Gamepad.Disconnect();
            entry.Gamepad.Dispose();
            entry.Gamepad = null;
            entry.RumbleHandler = null;
        }

        entry.ClientId = null;
        entry.DeviceName = string.Empty;
        entry.SendRumble = null;
        entry.DisconnectClient = null;
        entry.PingMs = 0;
        entry.IsWatchdogIdle = false;
        entry.TransportMode = "WS";
    }

    public void Dispose()
    {
        lock (_sync)
        {
            if (_disposed) return;
            _disposed = true;
        }

        _watchdogCts.Cancel();
        try { _watchdogTask.Wait(TimeSpan.FromSeconds(1)); } catch { /* ignore */ }
        _watchdogCts.Dispose();

        lock (_sync)
        {
            for (int i = 0; i < MaxSlots; i++)
            {
                ClearSlotLocked(_slots[i]);
            }
        }
    }

    private sealed class SlotEntry(int slotIndex)
    {
        public int SlotIndex { get; } = slotIndex;
        public InputPulseGuard PulseGuard { get; } = new();
        public IVirtualGamepad? Gamepad { get; set; }
        public Action<byte, byte>? RumbleHandler { get; set; }
        public string? ClientId { get; set; }
        public string DeviceName { get; set; } = string.Empty;
        public Action<byte, byte>? SendRumble { get; set; }
        public Func<Task>? DisconnectClient { get; set; }
        public int PingMs { get; set; }
        public DateTimeOffset LastPacketUtc { get; set; }
        public bool IsWatchdogIdle { get; set; }
        public string TransportMode { get; set; } = "WS";
        public bool IsOccupied => ClientId is not null;
    }
}
