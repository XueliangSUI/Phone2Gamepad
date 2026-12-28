using Phone2Gamepad.Protocol;
using Xunit;

namespace Phone2Gamepad.Tests;

public class ProtocolCodecTests
{
    [Fact]
    public void InputFrame_RoundTrips_AllFieldsAndExtremes()
    {
        var original = new GamepadState(
            Buttons: GamepadButtons.A | GamepadButtons.Y | GamepadButtons.DPadUp | GamepadButtons.LeftShoulder | GamepadButtons.Start,
            LeftTrigger: 255,
            RightTrigger: 128,
            LeftThumbX: -32768,
            LeftThumbY: 32767,
            RightThumbX: 12345,
            RightThumbY: -12345);

        byte[] buffer = new byte[ProtocolCodec.InputFrameSize];
        ProtocolCodec.WriteInputFrame(original, buffer);

        // Verify Little-Endian byte ordering explicitly
        ushort expectedMask = (ushort)original.Buttons;
        Assert.Equal((byte)(expectedMask & 0xFF), buffer[0]);
        Assert.Equal((byte)(expectedMask >> 8), buffer[1]);
        Assert.Equal(255, buffer[2]);
        Assert.Equal(128, buffer[3]);

        bool ok = ProtocolCodec.TryParseInputFrame(buffer, out GamepadState parsed);
        Assert.True(ok);
        Assert.Equal(original, parsed);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(11)]
    [InlineData(13)]
    public void InputFrame_RejectsInvalidLength(int length)
    {
        byte[] buffer = new byte[length];
        Assert.False(ProtocolCodec.TryParseInputFrame(buffer, out _));
    }

    [Fact]
    public void RumbleFrame_WritesTwoBytes()
    {
        byte[] buffer = new byte[ProtocolCodec.RumbleFrameSize];
        ProtocolCodec.WriteRumbleFrame(200, 75, buffer);
        Assert.Equal(200, buffer[0]);
        Assert.Equal(75, buffer[1]);
    }

    [Fact]
    public void PingPongFrame_RoundTripsTimestamp()
    {
        long ts = 9876543210123L;
        byte[] buffer = new byte[ProtocolCodec.PingFrameSize];
        ProtocolCodec.WritePingFrame(ts, buffer);

        Assert.Equal(ProtocolCodec.PingFrameType, buffer[0]);
        Assert.False(ProtocolCodec.TryParsePongFrame(buffer, out _));

        buffer[0] = ProtocolCodec.PongFrameType;
        Assert.True(ProtocolCodec.TryParsePongFrame(buffer, out long parsedTs));
        Assert.Equal(ts, parsedTs);
    }
}
