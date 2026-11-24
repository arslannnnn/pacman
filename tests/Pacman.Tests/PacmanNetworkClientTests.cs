using System.Net;
using System.Net.Sockets;
using Pacman.Client;
using Pacman.Shared;

namespace Pacman.Tests;

public sealed class PacmanNetworkClientTests
{
    [Fact]
    public async Task ConnectsSuccessfullyToLoopbackServer()
    {
        using var timeout = CreateTimeout();
        Guid connectionId = Guid.NewGuid();
        await using var server = CreateWelcomingServer(connectionId);
        await using var client = CreateClient(server.EndPoint, "PlayerOne");

        await client.ConnectAsync(timeout.Token);

        Assert.Equal(NetworkConnectionState.Connected, client.State);
        Assert.Equal($"127.0.0.1:{server.EndPoint.Port}", client.ServerAddress);
    }

    [Fact]
    public async Task SendsHelloAndWaitsForWelcome()
    {
        using var timeout = CreateTimeout();
        var helloReceived = new TaskCompletionSource<HelloMessage>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var allowWelcome = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        Guid connectionId = Guid.NewGuid();
        await using var server = new TestSocketServer(async (transport, cancellationToken) =>
        {
            HelloMessage hello = Assert.IsType<HelloMessage>(
                await transport.ReceiveAsync(cancellationToken));
            helloReceived.TrySetResult(hello);
            await allowWelcome.Task.WaitAsync(cancellationToken);
            await transport.SendAsync(
                new WelcomeMessage(ProtocolConstants.CurrentVersion, connectionId),
                cancellationToken);
            await transport.ReceiveAsync(cancellationToken);
        });
        await using var client = CreateClient(server.EndPoint, "HandshakePlayer");

        Task connecting = client.ConnectAsync(timeout.Token);
        HelloMessage received = await helloReceived.Task.WaitAsync(timeout.Token);

        Assert.Equal(ProtocolConstants.CurrentVersion, received.ProtocolVersion);
        Assert.Equal("HandshakePlayer", received.ClientName);
        Assert.False(connecting.IsCompleted);
        allowWelcome.TrySetResult();
        await connecting;
        Assert.Equal(NetworkConnectionState.Connected, client.State);
    }

    [Fact]
    public async Task StoresConnectionIdFromWelcome()
    {
        using var timeout = CreateTimeout();
        Guid expectedConnectionId = Guid.NewGuid();
        await using var server = CreateWelcomingServer(expectedConnectionId);
        await using var client = CreateClient(server.EndPoint, "IdentityPlayer");

        await client.ConnectAsync(timeout.Token);

        Assert.Equal(expectedConnectionId, client.ConnectionId);
    }

    [Fact]
    public async Task RejectsWelcomeWithIncompatibleProtocolVersion()
    {
        using var timeout = CreateTimeout();
        await using var server = new TestSocketServer(async (transport, cancellationToken) =>
        {
            Assert.IsType<HelloMessage>(await transport.ReceiveAsync(cancellationToken));
            await transport.SendAsync(
                new WelcomeMessage(ProtocolConstants.CurrentVersion + 1, Guid.NewGuid()),
                cancellationToken);
        });
        await using var client = CreateClient(server.EndPoint, "WrongVersion");

        PacmanConnectionException exception =
            await Assert.ThrowsAsync<PacmanConnectionException>(
                () => client.ConnectAsync(timeout.Token));

        Assert.Equal(ProtocolErrorCodes.IncompatibleProtocolVersion, exception.ServerErrorCode);
        Assert.Equal(NetworkConnectionState.ConnectionError, client.State);
    }

    [Fact]
    public async Task UnavailableServerProducesConnectionErrorWithoutHanging()
    {
        using var timeout = CreateTimeout();
        IPEndPoint unavailableEndPoint;

        using (var listener = new Socket(
            AddressFamily.InterNetwork,
            SocketType.Stream,
            ProtocolType.Tcp))
        {
            listener.Bind(new IPEndPoint(IPAddress.Loopback, 0));
            unavailableEndPoint = (IPEndPoint)listener.LocalEndPoint!;
        }

        await using var client = CreateClient(unavailableEndPoint, "Unavailable");

        await Assert.ThrowsAsync<SocketException>(() => client.ConnectAsync(timeout.Token));

        Assert.Equal(NetworkConnectionState.ConnectionError, client.State);
        ConnectionStateChangedEvent error = await WaitForEventAsync<ConnectionStateChangedEvent>(
            client,
            state => state.State == NetworkConnectionState.ConnectionError,
            timeout.Token);
        Assert.False(string.IsNullOrWhiteSpace(error.Detail));
    }

    [Fact]
    public async Task HandshakeTimeoutIsBounded()
    {
        using var timeout = CreateTimeout();
        var helloReceived = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        await using var server = new TestSocketServer(async (transport, cancellationToken) =>
        {
            Assert.IsType<HelloMessage>(await transport.ReceiveAsync(cancellationToken));
            helloReceived.TrySetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
        });
        await using var client = CreateClient(
            server.EndPoint,
            "TimeoutPlayer",
            handshakeTimeout: TimeSpan.FromMilliseconds(100));

        Task connecting = client.ConnectAsync(timeout.Token);
        await helloReceived.Task.WaitAsync(timeout.Token);

        await Assert.ThrowsAsync<TimeoutException>(() => connecting);
        Assert.Equal(NetworkConnectionState.ConnectionError, client.State);
    }

    [Fact]
    public async Task ReceivesPongThroughEventQueue()
    {
        using var timeout = CreateTimeout();
        Guid connectionId = Guid.NewGuid();
        await using var server = new TestSocketServer(async (transport, cancellationToken) =>
        {
            await CompleteHandshakeAsync(transport, connectionId, cancellationToken);
            PingMessage ping = Assert.IsType<PingMessage>(
                await transport.ReceiveAsync(cancellationToken));
            await transport.SendAsync(new PongMessage(ping.RequestId), cancellationToken);
            await transport.ReceiveAsync(cancellationToken);
        });
        await using var client = CreateClient(server.EndPoint, "PingPlayer");
        await client.ConnectAsync(timeout.Token);
        Guid requestId = Guid.NewGuid();

        await client.SendAsync(new PingMessage(requestId), timeout.Token);
        MessageReceivedEvent received = await WaitForEventAsync<MessageReceivedEvent>(
            client,
            item => item.Message is PongMessage pong && pong.RequestId == requestId,
            timeout.Token);

        Assert.Equal(requestId, Assert.IsType<PongMessage>(received.Message).RequestId);
    }

    [Fact]
    public async Task ReceivesServerErrorThroughEventQueue()
    {
        using var timeout = CreateTimeout();
        await using var server = new TestSocketServer(async (transport, cancellationToken) =>
        {
            await CompleteHandshakeAsync(transport, Guid.NewGuid(), cancellationToken);
            await transport.SendAsync(
                new ErrorMessage("test_error", "Safe server error."),
                cancellationToken);
            await transport.ReceiveAsync(cancellationToken);
        });
        await using var client = CreateClient(server.EndPoint, "ErrorPlayer");
        await client.ConnectAsync(timeout.Token);

        MessageReceivedEvent received = await WaitForEventAsync<MessageReceivedEvent>(
            client,
            item => item.Message is ErrorMessage,
            timeout.Token);
        ErrorMessage error = Assert.IsType<ErrorMessage>(received.Message);

        Assert.Equal("test_error", error.Code);
        Assert.Equal("Safe server error.", error.Message);
        Assert.Equal(NetworkConnectionState.Connected, client.State);
    }

    [Fact]
    public async Task DetectsGracefulServerDisconnect()
    {
        using var timeout = CreateTimeout();
        await using var server = new TestSocketServer(async (transport, cancellationToken) =>
        {
            await CompleteHandshakeAsync(transport, Guid.NewGuid(), cancellationToken);
        });
        await using var client = CreateClient(server.EndPoint, "DisconnectPlayer");
        await client.ConnectAsync(timeout.Token);

        ConnectionStateChangedEvent disconnected =
            await WaitForEventAsync<ConnectionStateChangedEvent>(
                client,
                state => state.State == NetworkConnectionState.Disconnected
                    && state.Detail is not null,
                timeout.Token);

        Assert.Equal(NetworkConnectionState.Disconnected, client.State);
        Assert.Contains("closed", disconnected.Detail!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task DisposeDuringHandshakeCancelsConnectionAttempt()
    {
        using var timeout = CreateTimeout();
        var helloReceived = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        await using var server = new TestSocketServer(async (transport, cancellationToken) =>
        {
            Assert.IsType<HelloMessage>(await transport.ReceiveAsync(cancellationToken));
            helloReceived.TrySetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
        });
        var client = CreateClient(
            server.EndPoint,
            "ClosingPlayer",
            handshakeTimeout: TimeSpan.FromSeconds(5));
        Task connecting = client.ConnectAsync(timeout.Token);
        await helloReceived.Task.WaitAsync(timeout.Token);

        await client.DisposeAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => connecting);
        Assert.Equal(NetworkConnectionState.Disconnected, client.State);
        await client.DisposeAsync();
    }

    [Fact]
    public async Task RepeatedConnectAsyncIsRejected()
    {
        using var timeout = CreateTimeout();
        await using var server = CreateWelcomingServer(Guid.NewGuid());
        await using var client = CreateClient(server.EndPoint, "SingleUsePlayer");
        await client.ConnectAsync(timeout.Token);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => client.ConnectAsync(timeout.Token));

        Assert.Equal(NetworkConnectionState.Connected, client.State);
    }

    [Fact]
    public async Task DisposeClosesUnderlyingSocket()
    {
        using var timeout = CreateTimeout();
        var serverObservedClose = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        await using var server = new TestSocketServer(async (transport, cancellationToken) =>
        {
            await CompleteHandshakeAsync(transport, Guid.NewGuid(), cancellationToken);
            ProtocolMessage? message = await transport.ReceiveAsync(cancellationToken);

            if (message is null)
            {
                serverObservedClose.TrySetResult();
            }
        });
        var client = CreateClient(server.EndPoint, "DisposePlayer");
        await client.ConnectAsync(timeout.Token);

        await client.DisposeAsync();

        await serverObservedClose.Task.WaitAsync(timeout.Token);
        Assert.Equal(NetworkConnectionState.Disconnected, client.State);
    }

    [Fact]
    public async Task TypedMessagesAreDeliveredWithoutRaylibDependency()
    {
        using var timeout = CreateTimeout();
        var expected = new RoomListMessage(
        [
            new RoomInfoDto(Guid.NewGuid(), "waiting", 1, 2),
        ]);
        await using var server = new TestSocketServer(async (transport, cancellationToken) =>
        {
            await CompleteHandshakeAsync(transport, Guid.NewGuid(), cancellationToken);
            await transport.SendAsync(expected, cancellationToken);
            await transport.ReceiveAsync(cancellationToken);
        });
        await using var client = CreateClient(server.EndPoint, "MessagePlayer");
        await client.ConnectAsync(timeout.Token);

        MessageReceivedEvent received = await WaitForEventAsync<MessageReceivedEvent>(
            client,
            item => item.Message is RoomListMessage,
            timeout.Token);
        RoomListMessage roomList = Assert.IsType<RoomListMessage>(received.Message);

        RoomInfoDto room = Assert.Single(roomList.Rooms);
        Assert.Equal(expected.Rooms[0], room);
    }

    [Fact]
    public async Task ReceivesSeveralSequentialMessagesInOrder()
    {
        using var timeout = CreateTimeout();
        Guid requestId = Guid.NewGuid();
        await using var server = new TestSocketServer(async (transport, cancellationToken) =>
        {
            await CompleteHandshakeAsync(transport, Guid.NewGuid(), cancellationToken);
            await transport.SendAsync(new PongMessage(requestId), cancellationToken);
            await transport.SendAsync(
                new ErrorMessage("after_pong", "Second message."),
                cancellationToken);
            await transport.SendAsync(new RoomListMessage([]), cancellationToken);
            await transport.ReceiveAsync(cancellationToken);
        });
        await using var client = CreateClient(server.EndPoint, "SequencePlayer");
        await client.ConnectAsync(timeout.Token);

        MessageReceivedEvent first = await WaitForEventAsync<MessageReceivedEvent>(
            client,
            item => item.Message is PongMessage,
            timeout.Token);
        MessageReceivedEvent second = await WaitForEventAsync<MessageReceivedEvent>(
            client,
            item => item.Message is ErrorMessage,
            timeout.Token);
        MessageReceivedEvent third = await WaitForEventAsync<MessageReceivedEvent>(
            client,
            item => item.Message is RoomListMessage,
            timeout.Token);

        Assert.Equal(requestId, Assert.IsType<PongMessage>(first.Message).RequestId);
        Assert.Equal("after_pong", Assert.IsType<ErrorMessage>(second.Message).Code);
        Assert.Empty(Assert.IsType<RoomListMessage>(third.Message).Rooms);
    }

    private static PacmanNetworkClient CreateClient(
        IPEndPoint endPoint,
        string name,
        TimeSpan? handshakeTimeout = null)
    {
        return new PacmanNetworkClient(new PacmanNetworkClientOptions(
            endPoint.Address.ToString(),
            endPoint.Port,
            name)
        {
            ConnectTimeout = TimeSpan.FromSeconds(1),
            HandshakeTimeout = handshakeTimeout ?? TimeSpan.FromSeconds(1),
            EventQueueCapacity = 32,
        });
    }

    private static TestSocketServer CreateWelcomingServer(Guid connectionId)
    {
        return new TestSocketServer(async (transport, cancellationToken) =>
        {
            await CompleteHandshakeAsync(transport, connectionId, cancellationToken);
            await transport.ReceiveAsync(cancellationToken);
        });
    }

    private static async Task CompleteHandshakeAsync(
        SocketMessageTransport transport,
        Guid connectionId,
        CancellationToken cancellationToken)
    {
        HelloMessage hello = Assert.IsType<HelloMessage>(
            await transport.ReceiveAsync(cancellationToken));
        Assert.Equal(ProtocolConstants.CurrentVersion, hello.ProtocolVersion);
        await transport.SendAsync(
            new WelcomeMessage(ProtocolConstants.CurrentVersion, connectionId),
            cancellationToken);
    }

    private static async Task<TEvent> WaitForEventAsync<TEvent>(
        PacmanNetworkClient client,
        Func<TEvent, bool> predicate,
        CancellationToken cancellationToken)
        where TEvent : PacmanNetworkEvent
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(5));

        while (true)
        {
            while (client.TryReadEvent(out PacmanNetworkEvent? networkEvent))
            {
                if (networkEvent is TEvent expected && predicate(expected))
                {
                    return expected;
                }
            }

            await timer.WaitForNextTickAsync(cancellationToken);
        }
    }

    private static CancellationTokenSource CreateTimeout()
    {
        return new CancellationTokenSource(TimeSpan.FromSeconds(5));
    }

    private sealed class TestSocketServer : IAsyncDisposable
    {
        private readonly Socket _listener;
        private readonly CancellationTokenSource _cancellation = new();
        private readonly Task _serverTask;

        public TestSocketServer(
            Func<SocketMessageTransport, CancellationToken, Task> connectionHandler)
        {
            _listener = new Socket(
                AddressFamily.InterNetwork,
                SocketType.Stream,
                ProtocolType.Tcp);
            _listener.Bind(new IPEndPoint(IPAddress.Loopback, 0));
            _listener.Listen(1);
            EndPoint = (IPEndPoint)_listener.LocalEndPoint!;
            _serverTask = RunAsync(connectionHandler, _cancellation.Token);
        }

        public IPEndPoint EndPoint { get; }

        public async ValueTask DisposeAsync()
        {
            _cancellation.Cancel();
            _listener.Dispose();

            try
            {
                await _serverTask;
            }
            catch (OperationCanceledException) when (_cancellation.IsCancellationRequested)
            {
            }
            catch (ObjectDisposedException) when (_cancellation.IsCancellationRequested)
            {
            }
            finally
            {
                _cancellation.Dispose();
            }
        }

        private async Task RunAsync(
            Func<SocketMessageTransport, CancellationToken, Task> connectionHandler,
            CancellationToken cancellationToken)
        {
            using Socket socket = await _listener.AcceptAsync(cancellationToken);
            using var transport = new SocketMessageTransport(socket);
            await connectionHandler(transport, cancellationToken);
        }
    }
}
