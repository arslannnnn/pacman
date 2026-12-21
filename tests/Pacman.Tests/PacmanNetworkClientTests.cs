using System.Net;
using System.Net.Sockets;
using Pacman.Client;
using Pacman.Server;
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

        // A closed loopback port can hit ConnectTimeout before Windows reports
        // connection refusal. Both paths must publish the same safe UI error.
        Exception? exception = await Record.ExceptionAsync(() => client.ConnectAsync(timeout.Token));
        Assert.True(exception is SocketException or TimeoutException,
            $"Expected connection refusal or timeout, got {exception?.GetType().Name ?? "no exception"}.");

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
            try
            {
                ProtocolMessage? message = await transport.ReceiveAsync(cancellationToken);

                if (message is null)
                {
                    serverObservedClose.TrySetResult();
                }
            }
            catch (SocketException)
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

    [Fact]
    public void DefaultHeartbeatIntervalIsFifteenSeconds()
    {
        var options = new PacmanNetworkClientOptions("127.0.0.1", 5000, "Player");

        Assert.Equal(TimeSpan.FromSeconds(15), options.HeartbeatInterval);
    }

    [Fact]
    public void NonPositiveHeartbeatIntervalIsRejected()
    {
        var options = new PacmanNetworkClientOptions("127.0.0.1", 5000, "Player")
        {
            HeartbeatInterval = TimeSpan.Zero,
        };

        Assert.Throws<ArgumentOutOfRangeException>(() => new PacmanNetworkClient(options));
    }

    [Fact]
    public async Task HeartbeatDoesNotStartBeforeWelcome()
    {
        using var timeout = CreateTimeout();
        TimeSpan heartbeatInterval = TimeSpan.FromMilliseconds(30);
        await using var server = new TestSocketServer(async (transport, cancellationToken) =>
        {
            Assert.IsType<HelloMessage>(await transport.ReceiveAsync(cancellationToken));
            Task<ProtocolMessage?> nextMessage = transport.ReceiveAsync(cancellationToken).AsTask();
            await WaitForDurationAsync(TimeSpan.FromMilliseconds(100), cancellationToken);
            Assert.False(nextMessage.IsCompleted);
            await transport.SendAsync(
                new WelcomeMessage(ProtocolConstants.CurrentVersion, Guid.NewGuid()),
                cancellationToken);
            PingMessage ping = Assert.IsType<PingMessage>(await nextMessage);
            await transport.SendAsync(new PongMessage(ping.RequestId), cancellationToken);
            await transport.ReceiveAsync(cancellationToken);
        });
        await using var client = CreateClient(
            server.EndPoint,
            "BeforeWelcome",
            heartbeatInterval: heartbeatInterval);

        await client.ConnectAsync(timeout.Token);

        Assert.Equal(NetworkConnectionState.Connected, client.State);
    }

    [Fact]
    public async Task HeartbeatStartsAfterSuccessfulHandshake()
    {
        using var timeout = CreateTimeout();
        var pingReceived = new TaskCompletionSource<PingMessage>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        await using var server = new TestSocketServer(async (transport, cancellationToken) =>
        {
            await CompleteHandshakeAsync(transport, Guid.NewGuid(), cancellationToken);
            PingMessage ping = Assert.IsType<PingMessage>(
                await transport.ReceiveAsync(cancellationToken));
            pingReceived.TrySetResult(ping);
            await transport.SendAsync(new PongMessage(ping.RequestId), cancellationToken);
            await transport.ReceiveAsync(cancellationToken);
        });
        await using var client = CreateClient(
            server.EndPoint,
            "HeartbeatPlayer",
            heartbeatInterval: TimeSpan.FromMilliseconds(30));

        await client.ConnectAsync(timeout.Token);
        PingMessage heartbeat = await pingReceived.Task.WaitAsync(timeout.Token);

        Assert.NotEqual(Guid.Empty, heartbeat.RequestId);
    }

    [Fact]
    public async Task ConsecutiveHeartbeatsUseUniqueRequestIds()
    {
        using var timeout = CreateTimeout();
        var heartbeatsReceived = new TaskCompletionSource<Guid[]>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        await using var server = new TestSocketServer(async (transport, cancellationToken) =>
        {
            await CompleteHandshakeAsync(transport, Guid.NewGuid(), cancellationToken);
            var requestIds = new Guid[2];

            for (int index = 0; index < requestIds.Length; index++)
            {
                PingMessage ping = Assert.IsType<PingMessage>(
                    await transport.ReceiveAsync(cancellationToken));
                requestIds[index] = ping.RequestId;
                await transport.SendAsync(new PongMessage(ping.RequestId), cancellationToken);
            }

            heartbeatsReceived.TrySetResult(requestIds);
            await transport.ReceiveAsync(cancellationToken);
        });
        await using var client = CreateClient(
            server.EndPoint,
            "UniqueHeartbeat",
            heartbeatInterval: TimeSpan.FromMilliseconds(30));

        await client.ConnectAsync(timeout.Token);
        Guid[] requestIds = await heartbeatsReceived.Task.WaitAsync(timeout.Token);

        Assert.All(requestIds, requestId => Assert.NotEqual(Guid.Empty, requestId));
        Assert.NotEqual(requestIds[0], requestIds[1]);
    }

    [Fact]
    public async Task ConfiguredHeartbeatIntervalIsUsed()
    {
        using var timeout = CreateTimeout();
        TimeSpan heartbeatInterval = TimeSpan.FromMilliseconds(150);
        var intervalChecked = new TaskCompletionSource<PingMessage>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        await using var server = new TestSocketServer(async (transport, cancellationToken) =>
        {
            await CompleteHandshakeAsync(transport, Guid.NewGuid(), cancellationToken);
            Task<ProtocolMessage?> heartbeat = transport.ReceiveAsync(cancellationToken).AsTask();
            await WaitForDurationAsync(TimeSpan.FromMilliseconds(60), cancellationToken);
            Assert.False(heartbeat.IsCompleted);
            PingMessage ping = Assert.IsType<PingMessage>(await heartbeat);
            intervalChecked.TrySetResult(ping);
            await transport.SendAsync(new PongMessage(ping.RequestId), cancellationToken);
            await transport.ReceiveAsync(cancellationToken);
        });
        await using var client = CreateClient(
            server.EndPoint,
            "ConfiguredInterval",
            heartbeatInterval: heartbeatInterval);

        await client.ConnectAsync(timeout.Token);
        PingMessage ping = await intervalChecked.Task.WaitAsync(timeout.Token);

        Assert.NotEqual(Guid.Empty, ping.RequestId);
    }

    [Fact]
    public async Task MatchingPongIsDeliveredAndAllowsNextHeartbeat()
    {
        using var timeout = CreateTimeout();
        TimeSpan heartbeatInterval = TimeSpan.FromMilliseconds(30);
        var firstPongSent = new TaskCompletionSource<Guid>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var secondPingReceived = new TaskCompletionSource<Guid>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        await using var server = new TestSocketServer(async (transport, cancellationToken) =>
        {
            await CompleteHandshakeAsync(transport, Guid.NewGuid(), cancellationToken);
            PingMessage first = Assert.IsType<PingMessage>(
                await transport.ReceiveAsync(cancellationToken));
            await transport.SendAsync(new PongMessage(first.RequestId), cancellationToken);
            firstPongSent.TrySetResult(first.RequestId);
            PingMessage second = Assert.IsType<PingMessage>(
                await transport.ReceiveAsync(cancellationToken));
            secondPingReceived.TrySetResult(second.RequestId);
            await transport.SendAsync(new PongMessage(second.RequestId), cancellationToken);
            await transport.ReceiveAsync(cancellationToken);
        });
        await using var client = CreateClient(
            server.EndPoint,
            "MatchingPong",
            heartbeatInterval: heartbeatInterval);
        await client.ConnectAsync(timeout.Token);
        Guid firstRequestId = await firstPongSent.Task.WaitAsync(timeout.Token);

        MessageReceivedEvent received = await WaitForEventAsync<MessageReceivedEvent>(
            client,
            item => item.Message is PongMessage pong && pong.RequestId == firstRequestId,
            timeout.Token);
        Guid secondRequestId = await secondPingReceived.Task.WaitAsync(timeout.Token);

        Assert.Equal(firstRequestId, Assert.IsType<PongMessage>(received.Message).RequestId);
        Assert.NotEqual(firstRequestId, secondRequestId);
    }

    [Fact]
    public async Task UnknownPongDoesNotClearPendingHeartbeatOrDisconnectClient()
    {
        using var timeout = CreateTimeout();
        TimeSpan heartbeatInterval = TimeSpan.FromMilliseconds(30);
        var verificationCompleted = new TaskCompletionSource<Guid[]>(
            TaskCreationOptions.RunContinuationsAsynchronously);
        await using var server = new TestSocketServer(async (transport, cancellationToken) =>
        {
            await CompleteHandshakeAsync(transport, Guid.NewGuid(), cancellationToken);
            PingMessage first = Assert.IsType<PingMessage>(
                await transport.ReceiveAsync(cancellationToken));
            Guid unknownRequestId = Guid.NewGuid();
            await transport.SendAsync(new PongMessage(unknownRequestId), cancellationToken);
            Task<ProtocolMessage?> nextHeartbeat = transport.ReceiveAsync(cancellationToken).AsTask();
            await WaitForDurationAsync(TimeSpan.FromMilliseconds(100), cancellationToken);
            Assert.False(nextHeartbeat.IsCompleted);
            await transport.SendAsync(new PongMessage(first.RequestId), cancellationToken);
            PingMessage second = Assert.IsType<PingMessage>(await nextHeartbeat);
            verificationCompleted.TrySetResult(
                [first.RequestId, unknownRequestId, second.RequestId]);
            await transport.SendAsync(new PongMessage(second.RequestId), cancellationToken);
            await transport.ReceiveAsync(cancellationToken);
        });
        await using var client = CreateClient(
            server.EndPoint,
            "UnknownPong",
            heartbeatInterval: heartbeatInterval);

        await client.ConnectAsync(timeout.Token);
        Guid[] ids = await verificationCompleted.Task.WaitAsync(timeout.Token);

        Assert.NotEqual(ids[0], ids[1]);
        Assert.NotEqual(ids[0], ids[2]);
        Assert.Equal(NetworkConnectionState.Connected, client.State);
    }

    [Fact]
    public async Task HeartbeatStopsAndSocketClosesOnDispose()
    {
        using var timeout = CreateTimeout();
        var firstHeartbeatReceived = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var closeObserved = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        await using var server = new TestSocketServer(async (transport, cancellationToken) =>
        {
            await CompleteHandshakeAsync(transport, Guid.NewGuid(), cancellationToken);
            PingMessage ping = Assert.IsType<PingMessage>(
                await transport.ReceiveAsync(cancellationToken));
            firstHeartbeatReceived.TrySetResult();
            await transport.SendAsync(new PongMessage(ping.RequestId), cancellationToken);

            try
            {
                if (await transport.ReceiveAsync(cancellationToken) is null)
                {
                    closeObserved.TrySetResult();
                }
            }
            catch (SocketException)
            {
                closeObserved.TrySetResult();
            }
        });
        var client = CreateClient(
            server.EndPoint,
            "DisposeHeartbeat",
            heartbeatInterval: TimeSpan.FromMilliseconds(30));
        await client.ConnectAsync(timeout.Token);
        await firstHeartbeatReceived.Task.WaitAsync(timeout.Token);

        await client.DisposeAsync();

        await closeObserved.Task.WaitAsync(timeout.Token);
        Assert.Equal(NetworkConnectionState.Disconnected, client.State);
    }

    [Fact]
    public async Task ServerCloseStopsHeartbeatWithoutLaterSocketWrites()
    {
        using var timeout = CreateTimeout();
        TimeSpan heartbeatInterval = TimeSpan.FromMilliseconds(50);
        var allowClose = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        await using var server = new TestSocketServer(async (transport, cancellationToken) =>
        {
            await CompleteHandshakeAsync(transport, Guid.NewGuid(), cancellationToken);
            await allowClose.Task.WaitAsync(cancellationToken);
        });
        await using var client = CreateClient(
            server.EndPoint,
            "ServerClose",
            heartbeatInterval: heartbeatInterval);
        await client.ConnectAsync(timeout.Token);

        allowClose.TrySetResult();
        await WaitForStateAsync(client, NetworkConnectionState.Disconnected, timeout.Token);
        await WaitForDurationAsync(TimeSpan.FromMilliseconds(150), timeout.Token);

        Assert.Equal(NetworkConnectionState.Disconnected, client.State);
    }

    [Fact]
    public async Task MissingPongDoesNotCreateParallelHeartbeatCycles()
    {
        using var timeout = CreateTimeout();
        TimeSpan heartbeatInterval = TimeSpan.FromMilliseconds(30);
        var cycleChecked = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        await using var server = new TestSocketServer(async (transport, cancellationToken) =>
        {
            await CompleteHandshakeAsync(transport, Guid.NewGuid(), cancellationToken);
            Assert.IsType<PingMessage>(await transport.ReceiveAsync(cancellationToken));
            Task<ProtocolMessage?> secondPing = transport.ReceiveAsync(cancellationToken).AsTask();
            await WaitForDurationAsync(TimeSpan.FromMilliseconds(120), cancellationToken);
            Assert.False(secondPing.IsCompleted);
            cycleChecked.TrySetResult();
            await secondPing;
        });
        await using var client = CreateClient(
            server.EndPoint,
            "SingleHeartbeatCycle",
            heartbeatInterval: heartbeatInterval);

        await client.ConnectAsync(timeout.Token);
        await cycleChecked.Task.WaitAsync(timeout.Token);

        Assert.Equal(NetworkConnectionState.Connected, client.State);
    }

    [Fact]
    public async Task AbruptSocketFailureStopsHeartbeatConnection()
    {
        using var timeout = CreateTimeout();
        var allowReset = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        await using var server = new TestSocketServer(
            async (transport, cancellationToken) =>
            {
                await CompleteHandshakeAsync(transport, Guid.NewGuid(), cancellationToken);
                await allowReset.Task.WaitAsync(cancellationToken);
            },
            resetOnHandlerCompletion: true);
        await using var client = CreateClient(
            server.EndPoint,
            "ResetHeartbeat",
            heartbeatInterval: TimeSpan.FromMilliseconds(30));
        await client.ConnectAsync(timeout.Token);

        allowReset.TrySetResult();
        await WaitForStateAsync(client, NetworkConnectionState.ConnectionError, timeout.Token);

        Assert.Equal(NetworkConnectionState.ConnectionError, client.State);
    }

    [Fact]
    public async Task RegularHeartbeatPreventsRealServerIdleTimeout()
    {
        using var timeout = CreateTimeout();
        TimeSpan idleTimeout = TimeSpan.FromMilliseconds(200);
        await using var server = new PacmanTcpServer(
            IPAddress.Loopback,
            0,
            idleTimeout: idleTimeout);
        await server.StartAsync(timeout.Token);
        await using var client = CreateClient(
            server.LocalEndPoint!,
            "RealServerHeartbeat",
            heartbeatInterval: TimeSpan.FromMilliseconds(40));
        await client.ConnectAsync(timeout.Token);

        await WaitForDurationAsync(TimeSpan.FromMilliseconds(700), timeout.Token);

        Assert.Equal(NetworkConnectionState.Connected, client.State);
        Assert.Equal(1, server.ActiveConnectionCount);
    }

    [Fact]
    public async Task SeveralClientsMaintainConnectionsWithHeartbeats()
    {
        using var timeout = CreateTimeout();
        TimeSpan idleTimeout = TimeSpan.FromMilliseconds(200);
        await using var server = new PacmanTcpServer(
            IPAddress.Loopback,
            0,
            idleTimeout: idleTimeout);
        await server.StartAsync(timeout.Token);
        await using var first = CreateClient(
            server.LocalEndPoint!,
            "HeartbeatOne",
            heartbeatInterval: TimeSpan.FromMilliseconds(40));
        await using var second = CreateClient(
            server.LocalEndPoint!,
            "HeartbeatTwo",
            heartbeatInterval: TimeSpan.FromMilliseconds(40));

        await Task.WhenAll(
            first.ConnectAsync(timeout.Token),
            second.ConnectAsync(timeout.Token));
        await WaitForDurationAsync(TimeSpan.FromMilliseconds(700), timeout.Token);

        Assert.Equal(NetworkConnectionState.Connected, first.State);
        Assert.Equal(NetworkConnectionState.Connected, second.State);
        Assert.Equal(2, server.ActiveConnectionCount);
    }

    [Fact]
    public async Task GameStateBurstIsCoalescedWhileCriticalEventsArePreserved()
    {
        using var timeout = CreateTimeout();
        Guid roomId = Guid.NewGuid();
        Guid playerId = Guid.NewGuid();
        var allowBurst = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var burstSent = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var result = new GameResultDto(playerId, "timeexpired", null, false);
        await using var server = new TestSocketServer(async (transport, cancellationToken) =>
        {
            await CompleteHandshakeAsync(transport, Guid.NewGuid(), cancellationToken);
            await allowBurst.Task.WaitAsync(cancellationToken);
            await transport.SendAsync(
                new RoomJoinedMessage(roomId, playerId, 1),
                cancellationToken);

            for (int snapshotNumber = 0; snapshotNumber < 1_000; snapshotNumber++)
            {
                await transport.SendAsync(
                    new GameStateMessage(CreateDeliveryState(roomId, snapshotNumber)),
                    cancellationToken);
            }

            await transport.SendAsync(
                new GameOverMessage(CreateDeliveryState(
                    roomId,
                    1_000,
                    status: "finished",
                    result: result)),
                cancellationToken);
            await transport.SendAsync(
                new ErrorMessage("after_game", "Critical event after snapshots."),
                cancellationToken);
            burstSent.TrySetResult();
            await transport.ReceiveAsync(cancellationToken);
        });
        await using var client = CreateClient(
            server.EndPoint,
            "SnapshotBurst",
            eventQueueCapacity: 4);
        var store = new ClientGameStateStore();
        await client.ConnectAsync(timeout.Token);
        DrainEvents(client, store);

        allowBurst.TrySetResult();
        await burstSent.Task.WaitAsync(timeout.Token);
        await DrainUntilAsync(
            client,
            store,
            () => store.Result is not null && store.LastServerError?.Code == "after_game",
            timeout.Token);
        int remainingEvents = DrainEvents(client, store);

        Assert.InRange(remainingEvents, 0, 1);
        Assert.Equal(roomId, store.CurrentRoomId);
        Assert.Equal(1_000, store.LastSnapshotNumber);
        Assert.Equal(result, store.Result);
        Assert.Equal("after_game", store.LastServerError!.Code);
        Assert.Equal(NetworkConnectionState.Connected, client.State);
    }

    [Fact]
    public async Task CriticalEventOverflowClosesConnectionExplicitly()
    {
        using var timeout = CreateTimeout();
        Guid roomId = Guid.NewGuid();
        var allowOverflow = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        var eventsSent = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);
        await using var server = new TestSocketServer(async (transport, cancellationToken) =>
        {
            await CompleteHandshakeAsync(transport, Guid.NewGuid(), cancellationToken);
            await allowOverflow.Task.WaitAsync(cancellationToken);
            await transport.SendAsync(new RoomCreatedMessage(roomId), cancellationToken);
            await transport.SendAsync(
                new RoomJoinedMessage(roomId, Guid.NewGuid(), 1),
                cancellationToken);
            await transport.SendAsync(
                new ErrorMessage("overflow_trigger", "Third critical event."),
                cancellationToken);
            eventsSent.TrySetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
        });
        await using var client = CreateClient(
            server.EndPoint,
            "CriticalOverflow",
            eventQueueCapacity: 2);
        await client.ConnectAsync(timeout.Token);
        while (client.TryReadEvent(out _))
        {
        }

        allowOverflow.TrySetResult();
        await eventsSent.Task.WaitAsync(timeout.Token);
        await WaitForStateAsync(client, NetworkConnectionState.ConnectionError, timeout.Token);

        Assert.Contains("event queue is full", client.LastError, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ChatBurstDoesNotDisplaceRoomJoinedGameOverOrSnapshots()
    {
        using var timeout = CreateTimeout();
        Guid room = Guid.NewGuid();
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var sent = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var server = new TestSocketServer(async (transport, token) =>
        {
            await CompleteHandshakeAsync(transport, Guid.NewGuid(), token);
            await start.Task.WaitAsync(token);
            await transport.SendAsync(new RoomJoinedMessage(room, Guid.NewGuid(), 1), token);
            for (int i = 0; i < 100; i++)
                await transport.SendAsync(new ChatMessage("Peer", $"msg{i}", "room", room, DateTimeOffset.UtcNow), token);
            await transport.SendAsync(new GameStateMessage(CreateDeliveryState(room, 10)), token);
            await transport.SendAsync(new GameOverMessage(CreateDeliveryState(room, 11, "finished")), token);
            sent.TrySetResult();
            await transport.ReceiveAsync(token);
        });
        await using var client = CreateClient(server.EndPoint, "Chat", eventQueueCapacity: 2);
        var store = new ClientGameStateStore();
        await client.ConnectAsync(timeout.Token);
        DrainEvents(client, store);
        start.SetResult();
        await sent.Task.WaitAsync(timeout.Token);
        await DrainUntilAsync(client, store, () => store.HasGameOverReceived, timeout.Token);
        Assert.Equal(room, store.CurrentRoomId);
        Assert.Equal(11, store.LastSnapshotNumber);
        Assert.Equal(NetworkConnectionState.Connected, client.State);
    }

    private static PacmanNetworkClient CreateClient(
        IPEndPoint endPoint,
        string name,
        TimeSpan? handshakeTimeout = null,
        TimeSpan? heartbeatInterval = null,
        int eventQueueCapacity = 32)
    {
        return new PacmanNetworkClient(new PacmanNetworkClientOptions(
            endPoint.Address.ToString(),
            endPoint.Port,
            name)
        {
            ConnectTimeout = TimeSpan.FromSeconds(1),
            HandshakeTimeout = handshakeTimeout ?? TimeSpan.FromSeconds(1),
            HeartbeatInterval = heartbeatInterval ?? TimeSpan.FromSeconds(15),
            EventQueueCapacity = eventQueueCapacity,
        });
    }

    private static GameStateDto CreateDeliveryState(
        Guid roomId,
        long snapshotNumber,
        string status = "running",
        GameResultDto? result = null)
    {
        return new GameStateDto(
            roomId,
            status,
            snapshotNumber,
            21,
            21,
            [],
            [],
            [],
            [],
            60_000,
            result);
    }

    private static int DrainEvents(
        PacmanNetworkClient client,
        ClientGameStateStore store)
    {
        int eventCount = 0;

        while (client.TryReadEvent(out PacmanNetworkEvent? networkEvent))
        {
            store.Apply(networkEvent);
            eventCount++;
        }

        return eventCount;
    }

    private static async Task DrainUntilAsync(
        PacmanNetworkClient client,
        ClientGameStateStore store,
        Func<bool> condition,
        CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(5));

        while (!condition())
        {
            DrainEvents(client, store);

            if (!condition())
            {
                await timer.WaitForNextTickAsync(cancellationToken);
            }
        }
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

    private static async Task WaitForStateAsync(
        PacmanNetworkClient client,
        NetworkConnectionState expectedState,
        CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(5));

        while (client.State != expectedState)
        {
            await timer.WaitForNextTickAsync(cancellationToken);
        }
    }

    private static async Task WaitForDurationAsync(
        TimeSpan duration,
        CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(duration);
        await timer.WaitForNextTickAsync(cancellationToken);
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
        private readonly bool _resetOnHandlerCompletion;

        public TestSocketServer(
            Func<SocketMessageTransport, CancellationToken, Task> connectionHandler,
            bool resetOnHandlerCompletion = false)
        {
            _resetOnHandlerCompletion = resetOnHandlerCompletion;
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
            catch (SocketException) when (_cancellation.IsCancellationRequested)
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

            if (_resetOnHandlerCompletion)
            {
                socket.LingerState = new LingerOption(enable: true, seconds: 0);
            }
        }
    }
}
