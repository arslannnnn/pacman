using Pacman.Shared;

namespace Pacman.Tests;

public sealed class MessageFramingTests
{
    [Fact]
    public void CreateFrame_WritesUnsignedLengthInBigEndianOrder()
    {
        byte[] payload = new byte[258];

        byte[] frame = MessageFraming.CreateFrame(payload);

        Assert.Equal(new byte[] { 0, 0, 1, 2 }, frame[..ProtocolConstants.LengthPrefixSize]);
        Assert.Equal(payload.Length, MessageFraming.ReadPayloadLength(frame[..4]));
    }

    [Theory]
    [InlineData(0u)]
    [InlineData((uint)ProtocolConstants.MaxMessageSize + 1)]
    [InlineData(uint.MaxValue)]
    public void ReadPayloadLength_RejectsInvalidLength(uint invalidLength)
    {
        byte[] prefix =
        [
            (byte)(invalidLength >> 24),
            (byte)(invalidLength >> 16),
            (byte)(invalidLength >> 8),
            (byte)invalidLength,
        ];

        Assert.Throws<ProtocolException>(() => MessageFraming.ReadPayloadLength(prefix));
    }
}
