using System.Buffers.Binary;

namespace Phone2Gamepad.Protocol;

/// <summary>
/// Zero-allocation Little-Endian binary codec for Phone2Gamepad WebSocket frames.
/// Frame type is distinguished by length:
/// - 12 bytes: Client -> PC gamepad input state
/// - 9 bytes:  Bidirectional Ping (0x01) / Pong (0x02) with int64 timestamp
/// - 2 bytes:  PC -> Client vibration rumble (large motor, small motor)
/// </summary>
public static class ProtocolCodec
{
    public const int InputFrameSize = 12;
    public const int PingFrameSize = 9;
    public const int RumbleFrameSize = 2;

    public const byte PingFrameType = 0x01;
    public const byte PongFrameType = 0x02;

    public static bool TryParseInputFrame(ReadOnlySpan<byte> buffer, out GamepadState state)
    {
        if (buffer.Length != InputFrameSize)
        {
            state = default;
            return false;
        }

        var buttons = (GamepadButtons)BinaryPrimitives.ReadUInt16LittleEndian(buffer[0..2]);
        byte lt = buffer[2];
        byte rt = buffer[3];
        short lx = BinaryPrimitives.ReadInt16LittleEndian(buffer[4..6]);
        short ly = BinaryPrimitives.ReadInt16LittleEndian(buffer[6..8]);
        short rx = BinaryPrimitives.ReadInt16LittleEndian(buffer[8..10]);
        short ry = BinaryPrimitives.ReadInt16LittleEndian(buffer[10..12]);

        state = new GamepadState(buttons, lt, rt, lx, ly, rx, ry);
        return true;
    }

    public static void WriteInputFrame(in GamepadState state, Span<byte> buffer)
    {
        if (buffer.Length < InputFrameSize)
            throw new ArgumentException($"Buffer must be at least {InputFrameSize} bytes.", nameof(buffer));

        BinaryPrimitives.WriteUInt16LittleEndian(buffer[0..2], (ushort)state.Buttons);
        buffer[2] = state.LeftTrigger;
        buffer[3] = state.RightTrigger;
        BinaryPrimitives.WriteInt16LittleEndian(buffer[4..6], state.LeftThumbX);
        BinaryPrimitives.WriteInt16LittleEndian(buffer[6..8], state.LeftThumbY);
        BinaryPrimitives.WriteInt16LittleEndian(buffer[8..10], state.RightThumbX);
        BinaryPrimitives.WriteInt16LittleEndian(buffer[10..12], state.RightThumbY);
    }

    public static void WriteRumbleFrame(byte largeMotor, byte smallMotor, Span<byte> buffer)
    {
        if (buffer.Length < RumbleFrameSize)
            throw new ArgumentException($"Buffer must be at least {RumbleFrameSize} bytes.", nameof(buffer));

        buffer[0] = largeMotor;
        buffer[1] = smallMotor;
    }

    public static void WritePingFrame(long timestampMs, Span<byte> buffer)
    {
        if (buffer.Length < PingFrameSize)
            throw new ArgumentException($"Buffer must be at least {PingFrameSize} bytes.", nameof(buffer));

        buffer[0] = PingFrameType;
        BinaryPrimitives.WriteInt64LittleEndian(buffer[1..9], timestampMs);
    }

    public static bool TryParsePongFrame(ReadOnlySpan<byte> buffer, out long timestampMs)
    {
        if (buffer.Length != PingFrameSize || buffer[0] != PongFrameType)
        {
            timestampMs = 0;
            return false;
        }

        timestampMs = BinaryPrimitives.ReadInt64LittleEndian(buffer[1..9]);
        return true;
    }
}
