using System.Net;
using System.Net.Sockets;
using System.Text;
using Pacman.Server;
using Pacman.Shared;

namespace Pacman.Tests;

public sealed class InvalidNetworkMessageTests
{
    [Theory]
    [InlineData("{")]
    [InlineData("{}")]
    [InlineData("{\"direction\":\"left\"}")]
    [InlineData("{\"type\":123}")]
    [InlineData("{\"type\":\"unknown_type\"}")]
    [InlineData("{\"type\":\"join_room\",\"roomId\":\"not-a-guid\"}")]
    public async Task StructurallyInvalidMessageReturnsStableErrorAndOnlyClosesItsClient(
        string invalidJson)
    {
        using var timeout = CreateTimeout();
        await using var server = await StartServerAsync(timeout.Token);
        await using var invalidClient = await ConnectAsync(server, "invalid", timeout.Token);

        await invalidClient.SendRawJsonAsync(invalidJson, timeout.Token);

        await AssertInvalidMessageAndClosedAsync(invalidClient, timeout.Token);
        await AssertHealthyClientCanPingAsync(server, timeout.Token);
    }

    [Theory]
    [InlineData(0u)]
    [InlineData((uint)ProtocolConstants.MaxMessageSize + 1)]
    [InlineData(uint.MaxValue)]
    public async Task InvalidLengthPrefixReturnsStableErrorAndClosesConnection(
        uint invalidLength)
    {
        using var timeout = CreateTimeout();
        await using var server = await StartServerAsync(timeout.Token);
        await using var client = await ConnectAsync(server, "invalid-frame", timeout.Token);
        byte[] prefix =
        [
            (byte)(invalidLength >> 24),
            (byte)(invalidLength >> 16),
            (byte)(invalidLength >> 8),
            (byte)invalidLength,
        ];

        await client.SendRawBytesAsync(prefix, timeout.Token);

        await AssertInvalidMessageAndClosedAsync(client, timeout.Token);
        Assert.True(server.IsRunning);
    }

    [Fact]
    public async Task RecoverableGameErrorsUseSpecificCodesAndConnectionRemainsUsable()
    {
        using var timeout = CreateTimeout();
        await using var server = await StartServerAsync(timeout.Token);
        await using var client = await ConnectAsync(server, "recoverable", timeout.Token);

        await client.SendAsync(new PlayerInputMessage("north"), timeout.Token);
        ErrorMessage invalidDirection = await client.ReceiveUntilAsync<ErrorMessage>(
            cancellationToken: timeout.Token);
        Assert.Equal("invalid_direction", invalidDirection.Code);

        await client.SendAsync(new PlayerInputMessage("right"), timeout.Token);
        ErrorMessage inputRejected = await client.ReceiveUntilAsync<ErrorMessage>(
            cancellationToken: timeout.Token);
        Assert.Equal("input_rejected", inputRejected.Code);

        await client.SendAsync(new JoinRoomMessage(Guid.NewGuid()), timeout.Token);
        ErrorMessage roomNotFound = await client.ReceiveUntilAsync<ErrorMessage>(
            cancellationToken: timeout.Token);
        Assert.Equal("room_not_found", roomNotFound.Code);

        await client.SendAsync(
            new WelcomeMessage(ProtocolConstants.CurrentVersion, Guid.NewGuid()),
            timeout.Token);
        ErrorMessage unexpectedMessage = await client.ReceiveUntilAsync<ErrorMessage>(
            cancellationToken: timeout.Token);
        Assert.Equal("unexpected_message", unexpectedMessage.Code);

        await AssertClientCanPingAsync(client, timeout.Token);
        Assert.True(server.IsRunning);
    }

    [Fact]
    public async Task MalformedMessageFromAnotherClientDoesNotInterruptActiveMatch()
    {
        using var timeout = CreateTimeout();
        await using var server = await StartServerAsync(timeout.Token);
        await using var first = await ConnectAsync(server, "first", timeout.Token);
        await using var second = await ConnectAsync(server, "second", timeout.Token);
        await using var invalidClient = await ConnectAsync(server, "invalid", timeout.Token);
        (RoomCreatedMessage room, _) = await CreateRoomAsync(first, timeout.Token);
        await JoinRoomAsync(second, room.RoomId, timeout.Token);
        GameStateMessage before = await first.ReceiveUntilAsync<GameStateMessage>(
            state => state.State.RoomId == room.RoomId,
            timeout.Token);

        await invalidClient.SendRawJsonAsync(
            "{\"type\":\"not_in_protocol\"}",
            timeout.Token);
        await AssertInvalidMessageAndClosedAsync(invalidClient, timeout.Token);

        GameStateMessage after = await first.ReceiveUntilAsync<GameStateMessage>(
            state => state.State.RoomId == room.RoomId
                && state.State.SnapshotNumber > before.State.SnapshotNumber,
            timeout.Token);
        Assert.Equal("running", after.State.Status);
        Assert.True(server.IsRunning);
    }

    [Fact]
    public async Task MalformedJsonBeforeHandshakeReturnsErrorAndClosesConnection()
    {
        using var timeout = CreateTimeout();
        await using var server = await StartServerAsync(timeout.Token);
        using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        await socket.ConnectAsync(server.LocalEndPoint!, timeout.Token);
        byte[] malformedFrame = MessageFraming.CreateFrame(Encoding.UTF8.GetBytes("{"));
        await SocketTestHelper.SendAllAsync(socket, malformedFrame, timeout.Token);
        using var transport = new SocketMessageTransport(socket);

        ErrorMessage error = Assert.IsType<ErrorMessage>(
            await transport.ReceiveAsync(timeout.Token));
        Assert.Equal("invalid_message", error.Code);
        Assert.Equal("The received frame or JSON message is invalid.", error.Message);
        Assert.Null(await transport.ReceiveAsync(timeout.Token));
        Assert.True(server.IsRunning);
    }

    private static async Task AssertInvalidMessageAndClosedAsync(
        NetworkTestClient client,
        CancellationToken cancellationToken)
    {
        ErrorMessage error = await client.ReceiveUntilAsync<ErrorMessage>(
            cancellationToken: cancellationToken);
        Assert.Equal("invalid_message", error.Code);
        Assert.Equal("The received frame or JSON message is invalid.", error.Message);
        Assert.Null(await client.Transport.ReceiveAsync(cancellationToken));
    }

    private static async Task AssertHealthyClientCanPingAsync(
        PacmanTcpServer server,
        CancellationToken cancellationToken)
    {
        await using var client = await ConnectAsync(server, "healthy", cancellationToken);
        await AssertClientCanPingAsync(client, cancellationToken);
        Assert.True(server.IsRunning);
    }

    private static async Task AssertClientCanPingAsync(
        NetworkTestClient client,
        CancellationToken cancellationToken)
    {
        Guid requestId = Guid.NewGuid();
        await client.SendAsync(new PingMessage(requestId), cancellationToken);
        PongMessage pong = await client.ReceiveUntilAsync<PongMessage>(
            message => message.RequestId == requestId,
            cancellationToken);
        Assert.Equal(requestId, pong.RequestId);
    }

    private static async Task<(RoomCreatedMessage Created, RoomJoinedMessage Joined)> CreateRoomAsync(
        NetworkTestClient client,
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
        NetworkTestClient client,
        Guid roomId,
        CancellationToken cancellationToken)
    {
        await client.SendAsync(new JoinRoomMessage(roomId), cancellationToken);
        return await client.ReceiveUntilAsync<RoomJoinedMessage>(
            message => message.RoomId == roomId,
            cancellationToken);
    }

    private static async Task<PacmanTcpServer> StartServerAsync(
        CancellationToken cancellationToken)
    {
        var server = new PacmanTcpServer(IPAddress.Loopback, 0);
        await server.StartAsync(cancellationToken);
        return server;
    }

    private static Task<NetworkTestClient> ConnectAsync(
        PacmanTcpServer server,
        string clientName,
        CancellationToken cancellationToken)
    {
        return NetworkTestClient.ConnectAsync(
            server.LocalEndPoint!,
            clientName,
            cancellationToken);
    }

    private static CancellationTokenSource CreateTimeout()
    {
        return new CancellationTokenSource(TimeSpan.FromSeconds(10));
    }
}
