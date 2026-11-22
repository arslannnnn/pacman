using System.Net.Sockets;

namespace Pacman.Shared;

/// <summary>
/// Reads and writes length-prefixed protocol messages over one connected socket.
/// Only one receive loop may consume a connection; concurrent sends are serialized.
/// </summary>
public sealed class SocketMessageTransport : IDisposable
{
    private readonly Socket _socket;
    private readonly SemaphoreSlim _sendLock = new(1, 1);
    private bool _disposed;

    public SocketMessageTransport(Socket socket)
    {
        ArgumentNullException.ThrowIfNull(socket);
        _socket = socket;
    }

    public async ValueTask<ProtocolMessage?> ReceiveAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        byte[] prefix = new byte[ProtocolConstants.LengthPrefixSize];
        bool receivedPrefix = await ReceiveExactlyAsync(
            prefix,
            allowEndOfStreamBeforeFirstByte: true,
            cancellationToken);

        if (!receivedPrefix)
        {
            return null;
        }

        int payloadLength = MessageFraming.ReadPayloadLength(prefix);
        byte[] payload = GC.AllocateUninitializedArray<byte>(payloadLength);
        await ReceiveExactlyAsync(
            payload,
            allowEndOfStreamBeforeFirstByte: false,
            cancellationToken);

        return ProtocolSerializer.Deserialize(payload);
    }

    public async ValueTask SendAsync(
        ProtocolMessage message,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        byte[] payload = ProtocolSerializer.Serialize(message);
        byte[] frame = MessageFraming.CreateFrame(payload);

        await _sendLock.WaitAsync(cancellationToken);

        try
        {
            int sentBytes = 0;

            while (sentBytes < frame.Length)
            {
                int sent = await _socket.SendAsync(
                    frame.AsMemory(sentBytes),
                    SocketFlags.None,
                    cancellationToken);

                if (sent == 0)
                {
                    throw new IOException("Socket closed before the complete frame was sent.");
                }

                sentBytes += sent;
            }
        }
        finally
        {
            _sendLock.Release();
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _sendLock.Dispose();
    }

    private async ValueTask<bool> ReceiveExactlyAsync(
        Memory<byte> buffer,
        bool allowEndOfStreamBeforeFirstByte,
        CancellationToken cancellationToken)
    {
        int receivedBytes = 0;

        while (receivedBytes < buffer.Length)
        {
            int received = await _socket.ReceiveAsync(
                buffer[receivedBytes..],
                SocketFlags.None,
                cancellationToken);

            if (received == 0)
            {
                if (receivedBytes == 0 && allowEndOfStreamBeforeFirstByte)
                {
                    return false;
                }

                throw new EndOfStreamException("Socket closed in the middle of a protocol frame.");
            }

            receivedBytes += received;
        }

        return true;
    }
}
