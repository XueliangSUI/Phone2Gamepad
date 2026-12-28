namespace Phone2Gamepad.Protocol;

/// <summary>
/// Immutable snapshot of a single Xbox 360 gamepad input frame (12 bytes on the wire).
/// </summary>
public readonly record struct GamepadState(
    GamepadButtons Buttons,
    byte LeftTrigger,
    byte RightTrigger,
    short LeftThumbX,
    short LeftThumbY,
    short RightThumbX,
    short RightThumbY)
{
    public static readonly GamepadState Neutral = new(GamepadButtons.None, 0, 0, 0, 0, 0, 0);
}
