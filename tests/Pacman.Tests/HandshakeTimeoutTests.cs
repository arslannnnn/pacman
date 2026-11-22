using System.Net;
using System.Net.Sockets;
using Pacman.Server;
using Pacman.Shared;

namespace Pacman.Tests;

public sealed class HandshakeTimeoutTests
{
    private static readonly TimeSpan ShortHandshakeTimeout = TimeSpan.FromMilliseconds(250);

    [Fact]
    public async Task ClientThatDoesNotSendHelloIsDisconnected()
    {
        using var testTimeout = CreateTestTimeout();
        await using var server = await StartServerAsync(testTimeout.Token);
        using Socket client = await ConnectSocketAsync(server, testTimeout.Token);

        await AssertConnectionClosedAsync(client, testTimeout.Token);

        Assert.Equal(0, server.ActiveConnectionCount);
    }

    [Fact]
    public async Task ClientThatSendsOnlyPartOfLengthPrefixIsDisconnected()
    {
        using var testTimeout = CreateTestTimeout();
        await using var server = await StartServerAsync(testTimeout.Token);
        using Socket client = await ConnectSocketAsync(server, testTimeout.Token);
        byte[] frame = CreateHelloFrame("partial-prefix");

        await SocketTestHelper.SendAllAsync(
            client,
            frame.AsMemory(0, ProtocolConstants.LengthPrefixSize - 1),
            testTimeout.Token);

        await AssertConnectionClosedAsync(client, testTimeout.Token);
    }

    [Fact]
    public async Task ClientThatSendsPrefixAndPartialJsonIsDisconnected()
    {
        using var testTimeout = CreateTestTimeout();
        await using var server = await StartServerAsync(testTimeout.Token);
        using Socket client = await ConnectSocketAsync(server, testTimeout.Token);
        byte[] frame = CreateHelloFrame("partial-json");
        int partialFrameLength = ProtocolConstants.LengthPrefixSize
            + ((frame.Length - ProtocolConstants.LengthPrefixSize) / 2);

        await SocketTestHelper.SendAllAsync(
            client,
            frame.AsMemory(0, partialFrameLength),
            testTimeout.Token);

        await AssertConnectionClosedAsync(client, testTimeout.Token);
    }

    [Fact]
    public async Task CompleteHelloBeforeDeadlineReceivesWelcome()
    {
        using var testTimeout = CreateTestTimeout();
        await using var server = await StartServerAsync(testTimeout.Token);
        using Socket client = await ConnectSocketAsync(server, testTimeout.Token);
        using var transport = new SocketMessageTransport(client);

        await transport.SendAsync(
            new HelloMessage(ProtocolConstants.CurrentVersion, "on-time"),
            testTimeout.Token);

        Assert.IsType<WelcomeMessage>(await transport.ReceiveAsync(testTimeout.Token));
    }

    [Fact]
    public async Task StalledClientDoesNotPreventAnotherHandshake()
    {
        using var testTimeout = CreateTestTimeout();
        await using var server = await StartServerAsync(testTimeout.Token);
        using Socket stalledClient = await ConnectSocketAsync(server, testTimeout.Token);
        using Socket activeClient = await ConnectSocketAsync(server, testTimeout.Token);
        using var activeTransport = new SocketMessageTransport(activeClient);

        await activeTransport.SendAsync(
            new HelloMessage(ProtocolConstants.CurrentVersion, "active"),
            testTimeout.Token);

        Assert.IsType<WelcomeMessage>(await activeTransport.ReceiveAsync(testTimeout.Token));
        await AssertConnectionClosedAsync(stalledClient, testTimeout.Token);
        Assert.True(server.IsRunning);
    }

    [Fact]
    public async Task InitialTimeoutDoesNotApplyAfterSuccessfulHandshake()
    {
        using var testTimeout = CreateTestTimeout();
        await using var server = await StartServerAsync(testTimeout.Token);
        using Socket client = await ConnectSocketAsync(server, testTimeout.Token);
        using var transport = new SocketMessageTransport(client);

        await transport.SendAsync(
            new HelloMessage(ProtocolConstants.CurrentVersion, "persistent"),
            testTimeout.Token);
        Assert.IsType<WelcomeMessage>(await transport.ReceiveAsync(testTimeout.Token));

        await Task.Delay(ShortHandshakeTimeout + TimeSpan.FromMilliseconds(250), testTimeout.Token);

        Guid requestId = Guid.NewGuid();
        await transport.SendAsync(new PingMessage(requestId), testTimeout.Token);
        PongMessage pong = Assert.IsType<PongMessage>(
            await transport.ReceiveAsync(testTimeout.Token));
        Assert.Equal(requestId, pong.RequestId);
    }

    private static async Task<PacmanTcpServer> StartServerAsync(
        CancellationToken cancellationToken)
    {
        var server = new PacmanTcpServer(
            IPAddress.Loopback,
            0,
            handshakeTimeout: ShortHandshakeTimeout);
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

    private static byte[] CreateHelloFrame(string clientName)
    {
        byte[] json = ProtocolSerializer.Serialize(
            new HelloMessage(ProtocolConstants.CurrentVersion, clientName));
        return MessageFraming.CreateFrame(json);
    }

    private static async Task AssertConnectionClosedAsync(
        Socket socket,
        CancellationToken cancellationToken)
    {
        byte[] buffer = new byte[1];
        int received = await socket.ReceiveAsync(buffer, SocketFlags.None, cancellationToken);
        Assert.Equal(0, received);
    }

    private static CancellationTokenSource CreateTestTimeout()
    {
        return new CancellationTokenSource(TimeSpan.FromSeconds(5));
    }
}
