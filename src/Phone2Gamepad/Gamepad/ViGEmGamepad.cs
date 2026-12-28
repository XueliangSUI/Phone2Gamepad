using Nefarius.ViGEm.Client;
using Nefarius.ViGEm.Client.Targets;
using Nefarius.ViGEm.Client.Targets.Xbox360;
using Phone2Gamepad.Protocol;

namespace Phone2Gamepad.Gamepad;

public sealed class ViGEmGamepad : IVirtualGamepad
{
    private readonly IXbox360Controller _controller;
    private readonly object _sync = new();
    private bool _isConnected;
    private bool _disposed;

    public bool IsConnected
    {
        get { lock (_sync) return _isConnected; }
    }

    public event Action<byte, byte>? VibrationReceived;

    public ViGEmGamepad(ViGEmClient client)
    {
        _controller = client.CreateXbox360Controller();
        _controller.AutoSubmitReport = false;
        _controller.FeedbackReceived += OnFeedbackReceived;
    }

    private void OnFeedbackReceived(object? sender, Xbox360FeedbackReceivedEventArgs e)
    {
        VibrationReceived?.Invoke(e.LargeMotor, e.SmallMotor);
    }

    public void Connect()
    {
        lock (_sync)
        {
            if (_disposed || _isConnected) return;
            _controller.Connect();
            _isConnected = true;
            ApplyStateLocked(GamepadState.Neutral);
        }
    }

    public void Disconnect()
    {
        lock (_sync)
        {
            if (_disposed || !_isConnected) return;
            try
            {
                ApplyStateLocked(GamepadState.Neutral);
                _controller.Disconnect();
            }
            catch
            {
                // Ignore driver disconnect errors during cleanup
            }
            finally
            {
                _isConnected = false;
            }
        }
    }

    public void SubmitState(in GamepadState state)
    {
        lock (_sync)
        {
            if (_disposed || !_isConnected) return;
            ApplyStateLocked(state);
        }
    }

    public void ResetAllInputs()
    {
        SubmitState(GamepadState.Neutral);
    }

    private void ApplyStateLocked(in GamepadState state)
    {
        var b = state.Buttons;
        _controller.SetButtonState(Xbox360Button.Up, b.HasFlag(GamepadButtons.DPadUp));
        _controller.SetButtonState(Xbox360Button.Down, b.HasFlag(GamepadButtons.DPadDown));
        _controller.SetButtonState(Xbox360Button.Left, b.HasFlag(GamepadButtons.DPadLeft));
        _controller.SetButtonState(Xbox360Button.Right, b.HasFlag(GamepadButtons.DPadRight));
        _controller.SetButtonState(Xbox360Button.Start, b.HasFlag(GamepadButtons.Start));
        _controller.SetButtonState(Xbox360Button.Back, b.HasFlag(GamepadButtons.Back));
        _controller.SetButtonState(Xbox360Button.LeftThumb, b.HasFlag(GamepadButtons.LeftThumb));
        _controller.SetButtonState(Xbox360Button.RightThumb, b.HasFlag(GamepadButtons.RightThumb));
        _controller.SetButtonState(Xbox360Button.LeftShoulder, b.HasFlag(GamepadButtons.LeftShoulder));
        _controller.SetButtonState(Xbox360Button.RightShoulder, b.HasFlag(GamepadButtons.RightShoulder));
        _controller.SetButtonState(Xbox360Button.Guide, b.HasFlag(GamepadButtons.Guide));
        _controller.SetButtonState(Xbox360Button.A, b.HasFlag(GamepadButtons.A));
        _controller.SetButtonState(Xbox360Button.B, b.HasFlag(GamepadButtons.B));
        _controller.SetButtonState(Xbox360Button.X, b.HasFlag(GamepadButtons.X));
        _controller.SetButtonState(Xbox360Button.Y, b.HasFlag(GamepadButtons.Y));

        _controller.SetSliderValue(Xbox360Slider.LeftTrigger, state.LeftTrigger);
        _controller.SetSliderValue(Xbox360Slider.RightTrigger, state.RightTrigger);

        _controller.SetAxisValue(Xbox360Axis.LeftThumbX, state.LeftThumbX);
        _controller.SetAxisValue(Xbox360Axis.LeftThumbY, state.LeftThumbY);
        _controller.SetAxisValue(Xbox360Axis.RightThumbX, state.RightThumbX);
        _controller.SetAxisValue(Xbox360Axis.RightThumbY, state.RightThumbY);

        _controller.SubmitReport();
    }

    public void Dispose()
    {
        lock (_sync)
        {
            if (_disposed) return;
            _controller.FeedbackReceived -= OnFeedbackReceived;
            if (_isConnected)
            {
                try
                {
                    ApplyStateLocked(GamepadState.Neutral);
                    _controller.Disconnect();
                }
                catch
                {
                    // Ignore
                }
                _isConnected = false;
            }
            _disposed = true;
        }
    }
}

public sealed class ViGEmGamepadFactory : IVirtualGamepadFactory
{
    private readonly object _sync = new();
    private ViGEmClient? _client;

    public bool IsDriverAvailable
    {
        get { lock (_sync) return _client is not null; }
    }

    public string? DriverError { get; private set; }

    public ViGEmGamepadFactory()
    {
        TryInitializeDriver();
    }

    public bool TryInitializeDriver()
    {
        lock (_sync)
        {
            if (_client is not null)
                return true;

            try
            {
                _client = new ViGEmClient();
                DriverError = null;
                return true;
            }
            catch (Exception ex)
            {
                DriverError = ex.Message;
                return false;
            }
        }
    }

    public IVirtualGamepad CreateGamepad()
    {
        lock (_sync)
        {
            if (_client is null)
                throw new InvalidOperationException($"ViGEmBus driver is not available: {DriverError}");

            return new ViGEmGamepad(_client);
        }
    }

    public void Dispose()
    {
        lock (_sync)
        {
            _client?.Dispose();
            _client = null;
        }
    }
}
