using System.Buffers.Binary;

namespace Pacman.Shared;

public static class MessageFraming
{
    public static byte[] CreateFrame(ReadOnlySpan<byte> payload)
    {
        ValidatePayloadLength(payload.Length);

        byte[] frame = GC.AllocateUninitializedArray<byte>(
            ProtocolConstants.LengthPrefixSize + payload.Length);

        BinaryPrimitives.WriteUInt32BigEndian(
            frame.AsSpan(0, ProtocolConstants.LengthPrefixSize),
            checked((uint)payload.Length));

        payload.CopyTo(frame.AsSpan(ProtocolConstants.LengthPrefixSize));
        return frame;
    }

    public static int ReadPayloadLength(ReadOnlySpan<byte> prefix)
    {
        if (prefix.Length != ProtocolConstants.LengthPrefixSize)
        {
            throw new ProtocolException(
                $"Length prefix must contain exactly {ProtocolConstants.LengthPrefixSize} bytes.");
        }

        uint payloadLength = BinaryPrimitives.ReadUInt32BigEndian(prefix);

        if (payloadLength == 0 || payloadLength > ProtocolConstants.MaxMessageSize)
        {
            throw new ProtocolException(
                $"Payload length {payloadLength} is outside the allowed range 1..{ProtocolConstants.MaxMessageSize}.");
        }

        return checked((int)payloadLength);
    }

    private static void ValidatePayloadLength(int payloadLength)
    {
        if (payloadLength <= 0 || payloadLength > ProtocolConstants.MaxMessageSize)
        {
            throw new ProtocolException(
                $"Payload length {payloadLength} is outside the allowed range 1..{ProtocolConstants.MaxMessageSize}.");
        }
    }
}
