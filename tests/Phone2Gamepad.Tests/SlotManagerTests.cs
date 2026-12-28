using Phone2Gamepad.Gamepad;
using Phone2Gamepad.Protocol;
using Xunit;

namespace Phone2Gamepad.Tests;

public class SlotManagerTests
{
    private sealed class FakeGamepad : IVirtualGamepad
    {
        public bool IsConnected { get; private set; }
        public GamepadState LastState { get; private set; } = GamepadState.Neutral;
        public int ResetCount { get; private set; }

        public event Action<byte, byte>? VibrationReceived;

        public void Connect() => IsConnected = true;
        public void Disconnect() => IsConnected = false;

        public void SubmitState(in GamepadState state)
        {
            LastState = state;
        }

        public void ResetAllInputs()
        {
            ResetCount++;
            LastState = GamepadState.Neutral;
        }

        public void TriggerVibration(byte large, byte small) => VibrationReceived?.Invoke(large, small);

        public void Dispose() => IsConnected = false;
    }

    private sealed class FakeGamepadFactory : IVirtualGamepadFactory
    {
        public bool IsDriverAvailable { get; set; } = true;
        public string? DriverError => IsDriverAvailable ? null : "Driver missing";
        public bool TryInitializeDriver() => IsDriverAvailable;
        public List<FakeGamepad> Created { get; } = [];

        public IVirtualGamepad CreateGamepad()
        {
            var gp = new FakeGamepad();
            Created.Add(gp);
            return gp;
        }

        public void Dispose() { }
    }

    [Fact]
    public void AcquireSlot_AssignsUpToFourAndRejectsFifth()
    {
        using var factory = new FakeGamepadFactory();
        using var mgr = new SlotManager(factory, startWatchdogLoop: false);

        for (int i = 0; i < 4; i++)
        {
            bool ok = mgr.TryAcquireSlot($"c{i}", $"Phone {i}", (_, _) => { }, () => Task.CompletedTask, out int slot);
            Assert.True(ok);
            Assert.Equal(i, slot);
        }

        bool fifth = mgr.TryAcquireSlot("c4", "Phone 4", (_, _) => { }, () => Task.CompletedTask, out int rejectedSlot);
        Assert.False(fifth);
        Assert.Equal(-1, rejectedSlot);
    }

    [Fact]
    public void ReconnectWithSameClientId_ReusesPreviousSlot()
    {
        using var factory = new FakeGamepadFactory();
        using var mgr = new SlotManager(factory, startWatchdogLoop: false);

        mgr.TryAcquireSlot("p1", "Phone1", (_, _) => { }, () => Task.CompletedTask, out int s1);
        mgr.TryAcquireSlot("p2", "Phone2", (_, _) => { }, () => Task.CompletedTask, out int s2);
        Assert.Equal(0, s1);
        Assert.Equal(1, s2);

        mgr.ReleaseClient("p2");

        bool ok = mgr.TryAcquireSlot("p2", "Phone2", (_, _) => { }, () => Task.CompletedTask, out int s2Again);
        Assert.True(ok);
        Assert.Equal(1, s2Again);
    }

    [Fact]
    public void SwapSlots_SwapsClientsAndReroutesInput()
    {
        using var factory = new FakeGamepadFactory();
        using var mgr = new SlotManager(factory, startWatchdogLoop: false);

        mgr.TryAcquireSlot("p1", "Phone1", (_, _) => { }, () => Task.CompletedTask, out _);
        mgr.TryAcquireSlot("p2", "Phone2", (_, _) => { }, () => Task.CompletedTask, out _);

        Assert.True(mgr.SwapSlots(0, 1));
        Assert.Equal(1, mgr.FindSlotForClient("p1"));
        Assert.Equal(0, mgr.FindSlotForClient("p2"));

        var stateA = new GamepadState(GamepadButtons.A, 255, 0, 1000, -1000, 0, 0);
        mgr.UpdateInputForClient("p2", stateA);

        // Slot 0 now belongs to p2, so Created[0] receives stateA
        Assert.Equal(stateA, factory.Created[0].LastState);
    }

    [Fact]
    public void Watchdog_ResetsInputsAfter500msTimeout()
    {
        using var factory = new FakeGamepadFactory();
        using var mgr = new SlotManager(factory, startWatchdogLoop: false);

        mgr.TryAcquireSlot("p1", "Phone1", (_, _) => { }, () => Task.CompletedTask, out _);
        var t0 = DateTimeOffset.UtcNow;
        var active = new GamepadState(GamepadButtons.B, 0, 255, 32767, 0, 0, 0);
        mgr.UpdateInputForClient("p1", active, t0);
        Assert.Equal(active, factory.Created[0].LastState);

        // Before 500ms -> still active
        mgr.CheckWatchdog(t0.AddMilliseconds(400));
        Assert.Equal(active, factory.Created[0].LastState);
        Assert.False(mgr.GetSnapshots()[0].IsWatchdogIdle);

        // At 500ms -> reset to neutral
        mgr.CheckWatchdog(t0.AddMilliseconds(500));
        Assert.Equal(GamepadState.Neutral, factory.Created[0].LastState);
        Assert.True(mgr.GetSnapshots()[0].IsWatchdogIdle);

        // Next packet clears watchdog idle
        mgr.UpdateInputForClient("p1", active, t0.AddMilliseconds(600));
        Assert.False(mgr.GetSnapshots()[0].IsWatchdogIdle);
        Assert.Equal(active, factory.Created[0].LastState);
    }

    [Fact]
    public void Vibration_ForwardsToClientCallback()
    {
        using var factory = new FakeGamepadFactory();
        using var mgr = new SlotManager(factory, startWatchdogLoop: false);

        byte gotLarge = 0, gotSmall = 0;
        mgr.TryAcquireSlot("p1", "Phone1", (l, s) => { gotLarge = l; gotSmall = s; }, () => Task.CompletedTask, out _);

        factory.Created[0].TriggerVibration(210, 95);
        Assert.Equal(210, gotLarge);
        Assert.Equal(95, gotSmall);
    }

    [Fact]
    public async Task KickSlot_DisconnectsClientAndFreesSlot()
    {
        using var factory = new FakeGamepadFactory();
        using var mgr = new SlotManager(factory, startWatchdogLoop: false);

        bool disconnected = false;
        mgr.TryAcquireSlot("p1", "Phone1", (_, _) => { }, () => { disconnected = true; return Task.CompletedTask; }, out _);

        await mgr.KickSlotAsync(0);
        Assert.True(disconnected);
        Assert.False(mgr.GetSnapshots()[0].IsConnected);
    }

    [Fact]
    public void PulseGuard_HoldsBurstTapForAtLeast40msOnPcSide()
    {
        using var factory = new FakeGamepadFactory();
        using var mgr = new SlotManager(factory, startWatchdogLoop: false);

        mgr.TryAcquireSlot("p1", "Phone1", (_, _) => { }, () => Task.CompletedTask, out _);
        var t0 = DateTimeOffset.UtcNow;

        // Simulate Wi-Fi burst: Down at t=0ms, Up at t=1ms
        mgr.UpdateInputForClient("p1", new GamepadState(GamepadButtons.A, 255, 0, 0, 0, 0, 0), t0);
        mgr.UpdateInputForClient("p1", GamepadState.Neutral, t0.AddMilliseconds(1));

        // Still held at t=1ms and t=30ms so 60Hz games / joy.cpl never miss the tap
        Assert.True(factory.Created[0].LastState.Buttons.HasFlag(GamepadButtons.A));
        Assert.Equal(255, factory.Created[0].LastState.LeftTrigger);

        mgr.CheckWatchdog(t0.AddMilliseconds(30));
        Assert.True(factory.Created[0].LastState.Buttons.HasFlag(GamepadButtons.A));

        // Cleanly released once >= 40ms has elapsed
        mgr.CheckWatchdog(t0.AddMilliseconds(45));
        Assert.Equal(GamepadState.Neutral, factory.Created[0].LastState);
    }

    [Fact]
    public void SwapSlots_MovingIntoEmptySlot_PreservesTransportAndReroutesInputAndRumble()
    {
        using var factory = new FakeGamepadFactory();
        using var mgr = new SlotManager(factory, startWatchdogLoop: false);

        byte gotLarge = 0, gotSmall = 0;
        mgr.TryAcquireSlot("p1", "Redmi", (l, s) => { gotLarge = l; gotSmall = s; }, () => Task.CompletedTask, out _);
        mgr.UpdateTransportModeForClient("p1", "UDP");
        mgr.UpdatePingForClient("p1", 4);

        // Move P1 down into empty P2
        Assert.True(mgr.SwapSlots(0, 1));

        var snaps = mgr.GetSnapshots();
        Assert.False(snaps[0].IsConnected);
        Assert.True(snaps[1].IsConnected);
        Assert.Equal("Redmi", snaps[1].DeviceName);
        Assert.Equal("UDP", snaps[1].TransportMode);
        Assert.Equal(4, snaps[1].PingMs);

        // Old P1 gamepad disconnected, new P2 gamepad connected
        Assert.False(factory.Created[0].IsConnected);
        Assert.True(factory.Created[1].IsConnected);

        // Input routes to new P2 gamepad
        var st = new GamepadState(GamepadButtons.X, 0, 255, 0, 0, 0, 0);
        mgr.UpdateInputForClient("p1", st);
        Assert.Equal(st, factory.Created[1].LastState);

        // Rumble from new P2 gamepad forwards to client
        factory.Created[1].TriggerVibration(150, 60);
        Assert.Equal(150, gotLarge);
        Assert.Equal(60, gotSmall);
    }
}
