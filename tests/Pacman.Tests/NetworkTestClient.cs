using System.Net;
using System.Net.Sockets;
using System.Text;
using Pacman.Shared;

namespace Pacman.Tests;

internal sealed class NetworkTestClient : IAsyncDisposable
{
    private readonly Socket _socket;
    private bool _disposed;

    private NetworkTestClient(Socket socket)
    {
        _socket = socket;
        Transport = new SocketMessageTransport(socket);
    }

    public SocketMessageTransport Transport { get; }

    public static async Task<NetworkTestClient> ConnectAsync(
        IPEndPoint endPoint,
        string clientName,
        CancellationToken cancellationToken)
    {
        var socket = new Socket(endPoint.AddressFamily, SocketType.Stream, ProtocolType.Tcp);

        try
        {
            await socket.ConnectAsync(endPoint, cancellationToken);
            var client = new NetworkTestClient(socket);
            await client.SendAsync(
                new HelloMessage(ProtocolConstants.CurrentVersion, clientName),
                cancellationToken);
            await client.ReceiveUntilAsync<WelcomeMessage>(cancellationToken: cancellationToken);
            return client;
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    public ValueTask SendAsync(
        ProtocolMessage message,
        CancellationToken cancellationToken)
    {
        return Transport.SendAsync(message, cancellationToken);
    }

    public async Task SendRawJsonAsync(string json, CancellationToken cancellationToken)
    {
        byte[] frame = MessageFraming.CreateFrame(Encoding.UTF8.GetBytes(json));
        await SocketTestHelper.SendAllAsync(_socket, frame, cancellationToken);
    }

    public Task SendRawBytesAsync(
        ReadOnlyMemory<byte> bytes,
        CancellationToken cancellationToken)
    {
        return SocketTestHelper.SendAllAsync(_socket, bytes, cancellationToken);
    }

    public async Task<T> ReceiveUntilAsync<T>(
        Func<T, bool>? predicate = null,
        CancellationToken cancellationToken = default)
        where T : ProtocolMessage
    {
        while (true)
        {
            ProtocolMessage? message = await Transport.ReceiveAsync(cancellationToken);

            if (message is null)
            {
                throw new EndOfStreamException($"Connection closed while waiting for {typeof(T).Name}.");
            }

            if (message is T expected && (predicate is null || predicate(expected)))
            {
                return expected;
            }
        }
    }

    public ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return ValueTask.CompletedTask;
        }

        _disposed = true;
        _socket.Dispose();
        Transport.Dispose();
        return ValueTask.CompletedTask;
    }
}
