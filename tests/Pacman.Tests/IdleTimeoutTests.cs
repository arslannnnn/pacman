using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using Pacman.Server;
using Pacman.Shared;

namespace Pacman.Tests;

public sealed class IdleTimeoutTests
{
    private static readonly TimeSpan ShortIdleTimeout = TimeSpan.FromMilliseconds(250);
    private static readonly TimeSpan MatchIdleTimeout = TimeSpan.FromMilliseconds(600);
    private static readonly TimeSpan HeartbeatPeriod = TimeSpan.FromMilliseconds(100);

    [Fact]
    public async Task HandshakenConnectionIsClosedAfterCompleteInactivity()
    {
        using var testTimeout = CreateTestTimeout();
        await using var server = await StartServerAsync(ShortIdleTimeout, testTimeout.Token);
        await using var client = await IdleTestClient.ConnectAsync(
            server,
            "inactive",
            testTimeout.Token);

        Assert.Null(await client.Transport.ReceiveAsync(testTimeout.Token));
        Assert.Equal(0, server.ActiveConnectionCount);
    }

    [Fact]
    public async Task RegularPingKeepsConnectionAlive()
    {
        using var testTimeout = CreateTestTimeout();
        await using var server = await StartServerAsync(ShortIdleTimeout, testTimeout.Token);
        await using var client = await IdleTestClient.ConnectAsync(
            server,
            "heartbeat",
            testTimeout.Token);
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(75));

        for (int index = 0; index < 6; index++)
        {
            await timer.WaitForNextTickAsync(testTimeout.Token);
            Guid requestId = Guid.NewGuid();
            await client.SendAsync(new PingMessage(requestId), testTimeout.Token);
            PongMessage pong = await client.ReceiveUntilAsync<PongMessage>(
                message => message.RequestId == requestId,
                testTimeout.Token);
            Assert.Equal(requestId, pong.RequestId);
        }

        Assert.True(server.IsRunning);
        Assert.Equal(1, server.ActiveConnectionCount);
    }

    [Fact]
    public async Task PlayersWithoutMovementStayConnectedWhenTheySendPing()
    {
        using var testTimeout = CreateTestTimeout();
        await using var server = await StartServerAsync(MatchIdleTimeout, testTimeout.Token);
        await using var first = await IdleTestClient.ConnectAsync(server, "first", testTimeout.Token);
        await using var second = await IdleTestClient.ConnectAsync(server, "second", testTimeout.Token);
        (RoomCreatedMessage room, _) = await CreateRoomAsync(first, testTimeout.Token);
        await JoinRoomAsync(second, room.RoomId, testTimeout.Token);
        using var timer = new PeriodicTimer(HeartbeatPeriod);

        for (int index = 0; index < 8; index++)
        {
            await timer.WaitForNextTickAsync(testTimeout.Token);
            Guid firstRequest = Guid.NewGuid();
            Guid secondRequest = Guid.NewGuid();
            await first.SendAsync(new PingMessage(firstRequest), testTimeout.Token);
            await second.SendAsync(new PingMessage(secondRequest), testTimeout.Token);
            await first.ReceiveUntilAsync<PongMessage>(
                pong => pong.RequestId == firstRequest,
                testTimeout.Token);
            await second.ReceiveUntilAsync<PongMessage>(
                pong => pong.RequestId == secondRequest,
                testTimeout.Token);
        }

        GameStateMessage state = await first.ReceiveUntilAsync<GameStateMessage>(
            message => message.State.RoomId == room.RoomId,
            testTimeout.Token);
        Assert.Equal("running", state.State.Status);
        Assert.Equal(2, server.ActiveConnectionCount);
    }

    [Fact]
    public async Task OutgoingGameStatesDoNotExtendInboundIdleDeadline()
    {
        using var testTimeout = CreateTestTimeout();
        await using var server = await StartServerAsync(MatchIdleTimeout, testTimeout.Token);
        await using var first = await IdleTestClient.ConnectAsync(server, "first", testTimeout.Token);
        await using var second = await IdleTestClient.ConnectAsync(server, "second", testTimeout.Token);
        (RoomCreatedMessage room, _) = await CreateRoomAsync(first, testTimeout.Token);
        await JoinRoomAsync(second, room.RoomId, testTimeout.Token);
        await first.ReceiveUntilAsync<GameStateMessage>(cancellationToken: testTimeout.Token);
        await second.ReceiveUntilAsync<GameStateMessage>(cancellationToken: testTimeout.Token);

        await WaitUntilAsync(
            () => server.ActiveConnectionCount == 0,
            testTimeout.Token);

        Assert.Equal(0, server.ActiveConnectionCount);
    }

    [Fact]
    public async Task PartialFrameDoesNotExtendIdleDeadline()
    {
        using var testTimeout = CreateTestTimeout();
        await using var server = await StartServerAsync(ShortIdleTimeout, testTimeout.Token);
        await using var client = await IdleTestClient.ConnectAsync(
            server,
            "partial-frame",
            testTimeout.Token);
        byte[] frame = MessageFraming.CreateFrame(
            ProtocolSerializer.Serialize(new PingMessage(Guid.NewGuid())));

        await SocketTestHelper.SendAllAsync(
            client.Socket,
            frame.AsMemory(0, ProtocolConstants.LengthPrefixSize + 1),
            testTimeout.Token);

        Assert.Null(await client.Transport.ReceiveAsync(testTimeout.Token));
    }

    [Fact]
    public async Task IdlePlayerDuringMatchLosesByForfeit()
    {
        using var testTimeout = CreateTestTimeout();
        await using var server = await StartServerAsync(MatchIdleTimeout, testTimeout.Token);
        await using var inactive = await IdleTestClient.ConnectAsync(
            server,
            "inactive",
            testTimeout.Token);
        await using var winner = await IdleTestClient.ConnectAsync(
            server,
            "winner",
            testTimeout.Token);
        (RoomCreatedMessage room, _) = await CreateRoomAsync(inactive, testTimeout.Token);
        RoomJoinedMessage winnerJoined = await JoinRoomAsync(
            winner,
            room.RoomId,
            testTimeout.Token);
        using var heartbeatCancellation = CancellationTokenSource.CreateLinkedTokenSource(
            testTimeout.Token);
        Task heartbeat = SendHeartbeatsAsync(winner, heartbeatCancellation.Token);

        try
        {
            GameOverMessage gameOver = await winner.ReceiveUntilAsync<GameOverMessage>(
                cancellationToken: testTimeout.Token);

            Assert.Equal("disconnect", gameOver.State.Result!.Reason);
            Assert.Equal(winnerJoined.PlayerId, gameOver.State.Result.WinnerPlayerId);
        }
        finally
        {
            await StopHeartbeatAsync(heartbeatCancellation, heartbeat);
        }
    }

    [Fact]
    public async Task IdlePlayerInOneRoomDoesNotAffectAnotherMatch()
    {
        using var testTimeout = CreateTestTimeout();
        await using var server = await StartServerAsync(MatchIdleTimeout, testTimeout.Token);
        await using var inactiveA = await IdleTestClient.ConnectAsync(server, "a1", testTimeout.Token);
        await using var activeA = await IdleTestClient.ConnectAsync(server, "a2", testTimeout.Token);
        await using var firstB = await IdleTestClient.ConnectAsync(server, "b1", testTimeout.Token);
        await using var secondB = await IdleTestClient.ConnectAsync(server, "b2", testTimeout.Token);
        (RoomCreatedMessage roomA, _) = await CreateRoomAsync(inactiveA, testTimeout.Token);
        await JoinRoomAsync(activeA, roomA.RoomId, testTimeout.Token);
        (RoomCreatedMessage roomB, _) = await CreateRoomAsync(firstB, testTimeout.Token);
        await JoinRoomAsync(secondB, roomB.RoomId, testTimeout.Token);
        GameStateMessage initialB = await firstB.ReceiveUntilAsync<GameStateMessage>(
            state => state.State.RoomId == roomB.RoomId,
            testTimeout.Token);
        using var heartbeatCancellation = CancellationTokenSource.CreateLinkedTokenSource(
            testTimeout.Token);
        Task[] heartbeats =
        [
            SendHeartbeatsAsync(activeA, heartbeatCancellation.Token),
            SendHeartbeatsAsync(firstB, heartbeatCancellation.Token),
            SendHeartbeatsAsync(secondB, heartbeatCancellation.Token),
        ];

        try
        {
            GameOverMessage gameOverA = await activeA.ReceiveUntilAsync<GameOverMessage>(
                state => state.State.RoomId == roomA.RoomId,
                testTimeout.Token);
            GameStateMessage laterB = await firstB.ReceiveUntilAsync<GameStateMessage>(
                state => state.State.RoomId == roomB.RoomId
                    && state.State.SnapshotNumber > initialB.State.SnapshotNumber,
                testTimeout.Token);

            Assert.Equal("disconnect", gameOverA.State.Result!.Reason);
            Assert.Equal("running", laterB.State.Status);
            Assert.True(server.IsRunning);
        }
        finally
        {
            await StopHeartbeatsAsync(heartbeatCancellation, heartbeats);
        }
    }

    [Fact]
    public async Task NormalServerStopIsNotReportedAsIdleTimeout()
    {
        using var testTimeout = CreateTestTimeout();
        var logMessages = new ConcurrentQueue<string>();
        await using var server = await StartServerAsync(
            ShortIdleTimeout,
            testTimeout.Token,
            logMessages.Enqueue);
        await using var client = await IdleTestClient.ConnectAsync(
            server,
            "shutdown",
            testTimeout.Token);

        await server.StopAsync(testTimeout.Token);

        Assert.False(server.IsRunning);
        Assert.Equal(0, server.ActiveConnectionCount);
        Assert.DoesNotContain(
            logMessages,
            message => message.Contains("входящей активности", StringComparison.Ordinal));
    }

    [Fact]
    public async Task FirstMessageOtherThanHelloIsRejectedAndConnectionIsClosed()
    {
        using var testTimeout = CreateTestTimeout();
        await using var server = await StartServerAsync(ShortIdleTimeout, testTimeout.Token);
        using Socket socket = await ConnectSocketAsync(server, testTimeout.Token);
        using var transport = new SocketMessageTransport(socket);

        await transport.SendAsync(new PingMessage(Guid.NewGuid()), testTimeout.Token);

        ErrorMessage error = Assert.IsType<ErrorMessage>(
            await transport.ReceiveAsync(testTimeout.Token));
        Assert.Equal("expected_hello", error.Code);
        Assert.Null(await transport.ReceiveAsync(testTimeout.Token));
    }

    private static async Task<PacmanTcpServer> StartServerAsync(
        TimeSpan idleTimeout,
        CancellationToken cancellationToken,
        Action<string>? log = null)
    {
        var server = new PacmanTcpServer(
            IPAddress.Loopback,
            0,
            log,
            idleTimeout: idleTimeout);
        await server.StartAsync(cancellationToken);
        return server;
    }

    private static async Task<Socket> ConnectSocketAsync(
        PacmanTcpServer server,
        CancellationToken cancellationToken)
    {
        var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);

        try
        {
            await socket.ConnectAsync(server.LocalEndPoint!, cancellationToken);
            return socket;
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    private static async Task<(RoomCreatedMessage Created, RoomJoinedMessage Joined)> CreateRoomAsync(
        IdleTestClient client,
        CancellationToken cancellationToken)
    {
        await client.SendAsync(new CreateRoomMessage(), cancellationToken);
        RoomCreatedMessage created = await client.ReceiveUntilAsync<RoomCreatedMessage>(
            cancellationToken: cancellationToken);
        RoomJoinedMessage joined = await client.ReceiveUntilAsync<RoomJoinedMessage>(
            message => message.RoomId == created.RoomId,
            cancellationToken);
        return (created, joined);
    }

    private static async Task<RoomJoinedMessage> JoinRoomAsync(
        IdleTestClient client,
        Guid roomId,
        CancellationToken cancellationToken)
    {
        await client.SendAsync(new JoinRoomMessage(roomId), cancellationToken);
        return await client.ReceiveUntilAsync<RoomJoinedMessage>(
            message => message.RoomId == roomId,
            cancellationToken);
    }

    private static async Task SendHeartbeatsAsync(
        IdleTestClient client,
        CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(HeartbeatPeriod);

        while (!cancellationToken.IsCancellationRequested)
        {
            await client.SendAsync(new PingMessage(Guid.NewGuid()), cancellationToken);
            await timer.WaitForNextTickAsync(cancellationToken);
        }
    }

    private static async Task StopHeartbeatAsync(
        CancellationTokenSource cancellation,
        Task heartbeat)
    {
        cancellation.Cancel();

        try
        {
            await heartbeat;
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            return;
        }
    }

    private static async Task StopHeartbeatsAsync(
        CancellationTokenSource cancellation,
        Task[] heartbeats)
    {
        cancellation.Cancel();

        try
        {
            await Task.WhenAll(heartbeats);
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            return;
        }
    }

    private static async Task WaitUntilAsync(
        Func<bool> condition,
        CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(10));

        while (!condition())
        {
            await timer.WaitForNextTickAsync(cancellationToken);
        }
    }

    private static CancellationTokenSource CreateTestTimeout()
    {
        return new CancellationTokenSource(TimeSpan.FromSeconds(10));
    }

    private sealed class IdleTestClient : IAsyncDisposable
    {
        private bool _disposed;

        private IdleTestClient(Socket socket)
        {
            Socket = socket;
            Transport = new SocketMessageTransport(socket);
        }

        public Socket Socket { get; }

        public SocketMessageTransport Transport { get; }

        public static async Task<IdleTestClient> ConnectAsync(
            PacmanTcpServer server,
            string clientName,
            CancellationToken cancellationToken)
        {
            Socket socket = await ConnectSocketAsync(server, cancellationToken);
            var client = new IdleTestClient(socket);

            try
            {
                await client.SendAsync(
                    new HelloMessage(ProtocolConstants.CurrentVersion, clientName),
                    cancellationToken);
                Assert.IsType<WelcomeMessage>(
                    await client.Transport.ReceiveAsync(cancellationToken));
                return client;
            }
            catch
            {
                await client.DisposeAsync();
                throw;
            }
        }

        public ValueTask SendAsync(
            ProtocolMessage message,
            CancellationToken cancellationToken)
        {
            return Transport.SendAsync(message, cancellationToken);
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
                    throw new EndOfStreamException(
                        $"Connection closed while waiting for {typeof(T).Name}.");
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
            Socket.Dispose();
            Transport.Dispose();
            return ValueTask.CompletedTask;
        }
    }
}
