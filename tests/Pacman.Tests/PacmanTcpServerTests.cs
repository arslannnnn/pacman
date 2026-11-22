using System.Net;
using System.Net.Sockets;
using Pacman.Server;
using Pacman.Shared;

namespace Pacman.Tests;

public sealed class PacmanTcpServerTests
{
    [Fact]
    public async Task Server_AcceptsAtLeastTwoClients()
    {
        using var timeout = CreateTimeout();
        await using var server = new PacmanTcpServer(IPAddress.Loopback, 0);
        await server.StartAsync(timeout.Token);

        await using var first = await TestClient.ConnectAsync(server.LocalEndPoint!, timeout.Token);
        await using var second = await TestClient.ConnectAsync(server.LocalEndPoint!, timeout.Token);

        WelcomeMessage firstWelcome = await first.HandshakeAsync("first", timeout.Token);
        WelcomeMessage secondWelcome = await second.HandshakeAsync("second", timeout.Token);

        Assert.NotEqual(firstWelcome.ConnectionId, secondWelcome.ConnectionId);
        Assert.Equal(2, server.ActiveConnectionCount);
    }

    [Fact]
    public async Task Server_AnswersPingWithMatchingPong()
    {
        using var timeout = CreateTimeout();
        await using var server = new PacmanTcpServer(IPAddress.Loopback, 0);
        await server.StartAsync(timeout.Token);
        await using var client = await TestClient.ConnectAsync(server.LocalEndPoint!, timeout.Token);
        await client.HandshakeAsync("ping-client", timeout.Token);
        Guid requestId = Guid.NewGuid();

        await client.Transport.SendAsync(new PingMessage(requestId), timeout.Token);
        ProtocolMessage? response = await client.Transport.ReceiveAsync(timeout.Token);

        PongMessage pong = Assert.IsType<PongMessage>(response);
        Assert.Equal(requestId, pong.RequestId);
    }

    [Fact]
    public async Task DisconnectingOneClient_DoesNotStopServerOrOtherClient()
    {
        using var timeout = CreateTimeout();
        await using var server = new PacmanTcpServer(IPAddress.Loopback, 0);
        await server.StartAsync(timeout.Token);
        await using var first = await TestClient.ConnectAsync(server.LocalEndPoint!, timeout.Token);
        await using var second = await TestClient.ConnectAsync(server.LocalEndPoint!, timeout.Token);
        await first.HandshakeAsync("disconnecting", timeout.Token);
        await second.HandshakeAsync("remaining", timeout.Token);

        await first.DisposeAsync();
        Guid requestId = Guid.NewGuid();
        await second.Transport.SendAsync(new PingMessage(requestId), timeout.Token);

        PongMessage pong = Assert.IsType<PongMessage>(
            await second.Transport.ReceiveAsync(timeout.Token));
        Assert.Equal(requestId, pong.RequestId);
        Assert.True(server.IsRunning);
    }

    [Fact]
    public async Task IncompatibleProtocolVersion_ReturnsErrorAndClosesConnection()
    {
        using var timeout = CreateTimeout();
        await using var server = new PacmanTcpServer(IPAddress.Loopback, 0);
        await server.StartAsync(timeout.Token);
        await using var client = await TestClient.ConnectAsync(server.LocalEndPoint!, timeout.Token);

        await client.Transport.SendAsync(
            new HelloMessage(ProtocolConstants.CurrentVersion + 1, "future-client"),
            timeout.Token);

        ErrorMessage error = Assert.IsType<ErrorMessage>(
            await client.Transport.ReceiveAsync(timeout.Token));
        Assert.Equal("incompatible_protocol_version", error.Code);
        Assert.Null(await client.Transport.ReceiveAsync(timeout.Token));
    }

    [Fact]
    public async Task StopAsync_ClosesListenerAndActiveConnections()
    {
        using var timeout = CreateTimeout();
        await using var server = new PacmanTcpServer(IPAddress.Loopback, 0);
        await server.StartAsync(timeout.Token);
        await using var client = await TestClient.ConnectAsync(server.LocalEndPoint!, timeout.Token);
        await client.HandshakeAsync("shutdown-client", timeout.Token);

        await server.StopAsync(timeout.Token);

        Assert.False(server.IsRunning);
        Assert.Equal(0, server.ActiveConnectionCount);
    }

    private static CancellationTokenSource CreateTimeout()
    {
        return new CancellationTokenSource(TimeSpan.FromSeconds(10));
    }

    private sealed class TestClient : IAsyncDisposable
    {
        private readonly Socket _socket;
        private bool _disposed;

        private TestClient(Socket socket)
        {
            _socket = socket;
            Transport = new SocketMessageTransport(socket);
        }

        public SocketMessageTransport Transport { get; }

        public static async Task<TestClient> ConnectAsync(
            IPEndPoint endPoint,
            CancellationToken cancellationToken)
        {
            var socket = new Socket(
                endPoint.AddressFamily,
                SocketType.Stream,
                ProtocolType.Tcp);

            try
            {
                await socket.ConnectAsync(endPoint, cancellationToken);
                return new TestClient(socket);
            }
            catch
            {
                socket.Dispose();
                throw;
            }
        }

        public async Task<WelcomeMessage> HandshakeAsync(
            string clientName,
            CancellationToken cancellationToken)
        {
            await Transport.SendAsync(
                new HelloMessage(ProtocolConstants.CurrentVersion, clientName),
                cancellationToken);

            return Assert.IsType<WelcomeMessage>(
                await Transport.ReceiveAsync(cancellationToken));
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
}
