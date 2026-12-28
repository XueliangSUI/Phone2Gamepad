using Phone2Gamepad.Protocol;

namespace Phone2Gamepad.Gamepad;

public interface IVirtualGamepad : IDisposable
{
    bool IsConnected { get; }

    /// <summary>
    /// Raised when the game sends rumble feedback (largeMotor, smallMotor).
    /// </summary>
    event Action<byte, byte>? VibrationReceived;

    void Connect();
    void Disconnect();
    void SubmitState(in GamepadState state);
    void ResetAllInputs();
}

public interface IVirtualGamepadFactory : IDisposable
{
    bool IsDriverAvailable { get; }
    string? DriverError { get; }
    bool TryInitializeDriver();
    IVirtualGamepad CreateGamepad();
}
