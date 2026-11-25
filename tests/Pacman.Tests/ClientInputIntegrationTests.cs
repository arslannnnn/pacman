using System.Net;
using Pacman.Client;
using Pacman.Server;
using Pacman.Shared;

namespace Pacman.Tests;

public sealed class ClientInputIntegrationTests
{
    [Fact]
    public async Task ControllerInputMovesAssignedPlayerForBothClients()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await using var server = new PacmanTcpServer(IPAddress.Loopback, 0);
        await server.StartAsync(timeout.Token);
        await using var firstNetwork = new PacmanNetworkClient(new PacmanNetworkClientOptions(
            server.LocalEndPoint!.Address.ToString(),
            server.LocalEndPoint.Port,
            "InputController"));
        await using var second = await NetworkTestClient.ConnectAsync(
            server.LocalEndPoint,
            "InputObserver",
            timeout.Token);
        var firstStore = new ClientGameStateStore();
        var inputController = new ClientInputController(firstNetwork, firstStore);
        await firstNetwork.ConnectAsync(timeout.Token);
        DrainEvents(firstNetwork, firstStore);

        await firstNetwork.SendAsync(new CreateRoomMessage(), timeout.Token);
        await PumpUntilAsync(
            firstNetwork,
            firstStore,
            () => firstStore.CurrentRoomId is not null && firstStore.PlayerId is not null,
            timeout.Token);
        Guid roomId = firstStore.CurrentRoomId!.Value;
        Guid firstPlayerId = firstStore.PlayerId!.Value;

        await second.SendAsync(new JoinRoomMessage(roomId), timeout.Token);
        await second.ReceiveUntilAsync<RoomJoinedMessage>(
            joined => joined.RoomId == roomId,
            timeout.Token);
        await second.ReceiveUntilAsync<GameStateMessage>(
            state => state.State.RoomId == roomId,
            timeout.Token);
        await PumpUntilAsync(
            firstNetwork,
            firstStore,
            () => firstStore.RoomStatus == "running" && firstStore.LastGameState is not null,
            timeout.Token);

        bool sent = await inputController.TrySendAsync(
            new ClientDirectionalKeys(D: true),
            timeout.Token);
        GameStateMessage observed = await second.ReceiveUntilAsync<GameStateMessage>(
            state => state.State.Players.Any(player =>
                player.PlayerId == firstPlayerId
                && player.Position == new GridPointDto(2, 1)),
            timeout.Token);

        Assert.True(sent);
        NetworkPlayerDto movedPlayer = observed.State.Players.Single(
            player => player.PlayerId == firstPlayerId);
        Assert.Equal(new GridPointDto(2, 1), movedPlayer.Position);
        Assert.Equal(10, movedPlayer.Score);
    }

    [Fact]
    public async Task RawPlayerIdSubstitutionCannotControlOtherPlayer()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await using var server = new PacmanTcpServer(IPAddress.Loopback, 0);
        await server.StartAsync(timeout.Token);
        await using var attacker = await NetworkTestClient.ConnectAsync(
            server.LocalEndPoint!,
            "InputAttacker",
            timeout.Token);
        await using var other = await NetworkTestClient.ConnectAsync(
            server.LocalEndPoint!,
            "InputOther",
            timeout.Token);

        await attacker.SendAsync(new CreateRoomMessage(), timeout.Token);
        RoomCreatedMessage created = await attacker.ReceiveUntilAsync<RoomCreatedMessage>(
            cancellationToken: timeout.Token);
        await attacker.ReceiveUntilAsync<RoomJoinedMessage>(
            joined => joined.RoomId == created.RoomId,
            timeout.Token);
        await other.SendAsync(new JoinRoomMessage(created.RoomId), timeout.Token);
        RoomJoinedMessage otherJoined = await other.ReceiveUntilAsync<RoomJoinedMessage>(
            joined => joined.RoomId == created.RoomId,
            timeout.Token);
        await other.ReceiveUntilAsync<GameStateMessage>(
            state => state.State.RoomId == created.RoomId,
            timeout.Token);

        await attacker.SendRawJsonAsync(
            $"{{\"type\":\"player_input\",\"direction\":\"left\","
                + $"\"playerId\":\"{otherJoined.PlayerId}\"}}",
            timeout.Token);
        ErrorMessage error = await attacker.ReceiveUntilAsync<ErrorMessage>(
            cancellationToken: timeout.Token);
        GameOverMessage gameOver = await other.ReceiveUntilAsync<GameOverMessage>(
            state => state.State.RoomId == created.RoomId,
            timeout.Token);

        Assert.Equal(ProtocolErrorCodes.InvalidMessage, error.Code);
        NetworkPlayerDto otherPlayer = gameOver.State.Players.Single(
            player => player.PlayerId == otherJoined.PlayerId);
        Assert.Equal(new GridPointDto(19, 1), otherPlayer.Position);
        Assert.Equal(0, otherPlayer.Score);
    }

    private static async Task PumpUntilAsync(
        PacmanNetworkClient network,
        ClientGameStateStore store,
        Func<bool> condition,
        CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(5));

        while (!condition())
        {
            DrainEvents(network, store);

            if (!condition())
            {
                await timer.WaitForNextTickAsync(cancellationToken);
            }
        }
    }

    private static void DrainEvents(
        PacmanNetworkClient network,
        ClientGameStateStore store)
    {
        while (network.TryReadEvent(out PacmanNetworkEvent? networkEvent))
        {
            store.Apply(networkEvent);
        }
    }
}
