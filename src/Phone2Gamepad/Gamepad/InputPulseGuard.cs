using Phone2Gamepad.Protocol;

namespace Phone2Gamepad.Gamepad;

/// <summary>
/// PC-side minimum hold guard (default 40ms) that prevents ultra-short taps or
/// Wi-Fi packet bursts (where Down and Up arrive &lt;1ms apart) from being missed
/// by 60Hz games and joy.cpl polling.
/// Adds 0ms latency to presses and 0ms latency to holds &gt;= MinHoldMs.
/// </summary>
public sealed class InputPulseGuard
{
    public const int MinHoldMs = 40;

    private readonly long[] _buttonDownAt = new long[16];
    private long _ltDownAt;
    private long _rtDownAt;

    private GamepadState _desired = GamepadState.Neutral;
    private GamepadState _effective = GamepadState.Neutral;
    private bool _hasPendingRelease;

    public GamepadState ProcessInput(in GamepadState incoming, long nowMs)
    {
        ushort prevDesiredButtons = (ushort)_desired.Buttons;
        ushort inButtons = (ushort)incoming.Buttons;

        // Record press timestamps on 0 -> 1 transitions
        for (int bit = 0; bit < 16; bit++)
        {
            ushort mask = (ushort)(1 << bit);
            if ((inButtons & mask) != 0 && (prevDesiredButtons & mask) == 0)
            {
                _buttonDownAt[bit] = nowMs;
            }
        }

        if (incoming.LeftTrigger > 0 && _desired.LeftTrigger == 0)
            _ltDownAt = nowMs;
        if (incoming.RightTrigger > 0 && _desired.RightTrigger == 0)
            _rtDownAt = nowMs;

        _desired = incoming;
        _effective = ComputeEffective(nowMs);
        return _effective;
    }

    public bool TryFlushPending(long nowMs, out GamepadState updatedState)
    {
        if (!_hasPendingRelease)
        {
            updatedState = default;
            return false;
        }

        var next = ComputeEffective(nowMs);
        if (next == _effective)
        {
            updatedState = default;
            return false;
        }

        _effective = next;
        updatedState = next;
        return true;
    }

    public void Reset()
    {
        Array.Clear(_buttonDownAt);
        _ltDownAt = 0;
        _rtDownAt = 0;
        _desired = GamepadState.Neutral;
        _effective = GamepadState.Neutral;
        _hasPendingRelease = false;
    }

    private GamepadState ComputeEffective(long nowMs)
    {
        ushort desiredButtons = (ushort)_desired.Buttons;
        ushort outButtons = desiredButtons;
        bool pending = false;

        for (int bit = 0; bit < 16; bit++)
        {
            ushort mask = (ushort)(1 << bit);
            if ((desiredButtons & mask) == 0 && _buttonDownAt[bit] > 0)
            {
                if (nowMs - _buttonDownAt[bit] < MinHoldMs)
                {
                    outButtons |= mask;
                    pending = true;
                }
                else
                {
                    _buttonDownAt[bit] = 0;
                }
            }
        }

        byte outLt = _desired.LeftTrigger;
        if (outLt == 0 && _ltDownAt > 0)
        {
            if (nowMs - _ltDownAt < MinHoldMs)
            {
                outLt = 255;
                pending = true;
            }
            else
            {
                _ltDownAt = 0;
            }
        }

        byte outRt = _desired.RightTrigger;
        if (outRt == 0 && _rtDownAt > 0)
        {
            if (nowMs - _rtDownAt < MinHoldMs)
            {
                outRt = 255;
                pending = true;
            }
            else
            {
                _rtDownAt = 0;
            }
        }

        _hasPendingRelease = pending;
        return _desired with
        {
            Buttons = (GamepadButtons)outButtons,
            LeftTrigger = outLt,
            RightTrigger = outRt,
        };
    }
}
