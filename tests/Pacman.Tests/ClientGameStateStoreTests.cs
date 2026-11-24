using Pacman.Client;
using Pacman.Shared;

namespace Pacman.Tests;

public sealed class ClientGameStateStoreTests
{
    private static readonly Guid RoomId =
        Guid.Parse("10000000-0000-0000-0000-000000000001");
    private static readonly Guid OtherRoomId =
        Guid.Parse("20000000-0000-0000-0000-000000000002");
    private static readonly Guid PlayerId =
        Guid.Parse("30000000-0000-0000-0000-000000000003");

    [Fact]
    public void InitialStateIsEmptyAndDisconnected()
    {
        var store = new ClientGameStateStore();

        Assert.Null(store.CurrentRoomId);
        Assert.Null(store.PlayerId);
        Assert.Null(store.RoomStatus);
        Assert.Null(store.LastGameState);
        Assert.Null(store.LastSnapshotNumber);
        Assert.Null(store.Result);
        Assert.Null(store.LastServerError);
        Assert.Equal(NetworkConnectionState.Disconnected, store.ConnectionState);
        Assert.Null(store.LastNetworkError);
    }

    [Fact]
    public void RoomCreatedSetsCurrentRoomWithoutInventingGameState()
    {
        var store = new ClientGameStateStore();

        bool applied = Apply(store, new RoomCreatedMessage(RoomId));

        Assert.True(applied);
        Assert.Equal(RoomId, store.CurrentRoomId);
        Assert.Null(store.PlayerId);
        Assert.Null(store.RoomStatus);
        Assert.Null(store.LastGameState);
    }

    [Fact]
    public void RoomJoinedStoresServerAssignedPlayerId()
    {
        var store = new ClientGameStateStore();

        bool applied = Apply(store, new RoomJoinedMessage(RoomId, PlayerId, 1));

        Assert.True(applied);
        Assert.Equal(RoomId, store.CurrentRoomId);
        Assert.Equal(PlayerId, store.PlayerId);
    }

    [Fact]
    public void RoomStateUpdatesOnlyCurrentRoomMetadata()
    {
        ClientGameStateStore store = CreateJoinedStore();
        var room = new RoomStateDto(RoomId, "waiting", 0, 1, 2, null);

        bool applied = Apply(store, new RoomStateMessage(room));

        Assert.True(applied);
        Assert.Equal("waiting", store.RoomStatus);
        Assert.Null(store.LastGameState);
        Assert.Null(store.LastSnapshotNumber);
    }

    [Fact]
    public void GameStateStoresLatestServerSnapshot()
    {
        ClientGameStateStore store = CreateJoinedStore();
        GameStateDto state = CreateGameState(RoomId, snapshotNumber: 7);

        bool applied = Apply(store, new GameStateMessage(state));

        Assert.True(applied);
        Assert.Equal(7, store.LastSnapshotNumber);
        Assert.Equal("running", store.RoomStatus);
        Assert.Equal(state.RoomId, store.LastGameState!.RoomId);
        Assert.Equal(state.SnapshotNumber, store.LastGameState.SnapshotNumber);
        Assert.Equal(state.Players, store.LastGameState.Players);
    }

    [Fact]
    public void CoordinatesScoresAndTimeAreStoredWithoutClientCalculation()
    {
        ClientGameStateStore store = CreateJoinedStore();
        GameStateDto state = CreateGameState(
            RoomId,
            snapshotNumber: 8,
            position: new GridPointDto(17, 11),
            score: 730,
            remainingTimeMilliseconds: 42_123);

        Apply(store, new GameStateMessage(state));
        GameStateDto stored = Assert.IsType<GameStateDto>(store.LastGameState);
        NetworkPlayerDto player = Assert.Single(stored.Players);

        Assert.Equal(new GridPointDto(17, 11), player.Position);
        Assert.Equal(730, player.Score);
        Assert.Equal(2, player.Lives);
        Assert.Equal(42_123, stored.RemainingTimeMilliseconds);
        Assert.Equal(state.RemainingPellets, stored.RemainingPellets);
        Assert.Equal(state.Ghosts, stored.Ghosts);
    }

    [Fact]
    public void OlderSnapshotIsIgnored()
    {
        ClientGameStateStore store = CreateJoinedStore();
        Apply(store, new GameStateMessage(CreateGameState(RoomId, 10, score: 100)));

        bool applied = Apply(
            store,
            new GameStateMessage(CreateGameState(RoomId, 9, score: 999)));

        Assert.False(applied);
        Assert.Equal(10, store.LastSnapshotNumber);
        Assert.Equal(100, Assert.Single(store.LastGameState!.Players).Score);
    }

    [Fact]
    public void DuplicateSnapshotCannotRollStateBack()
    {
        ClientGameStateStore store = CreateJoinedStore();
        Apply(store, new GameStateMessage(CreateGameState(RoomId, 10, score: 100)));

        bool applied = Apply(
            store,
            new GameStateMessage(CreateGameState(RoomId, 10, score: 5)));

        Assert.False(applied);
        Assert.Equal(100, Assert.Single(store.LastGameState!.Players).Score);
    }

    [Fact]
    public void SnapshotFromAnotherRoomIsRejected()
    {
        ClientGameStateStore store = CreateJoinedStore();

        bool applied = Apply(
            store,
            new GameStateMessage(CreateGameState(OtherRoomId, 1)));

        Assert.False(applied);
        Assert.Equal(RoomId, store.CurrentRoomId);
        Assert.Null(store.LastGameState);
    }

    [Fact]
    public void RoomLeftClearsRoomAndGameData()
    {
        ClientGameStateStore store = CreateJoinedStore();
        Apply(store, new GameStateMessage(CreateGameState(RoomId, 5)));

        bool applied = Apply(store, new RoomLeftMessage(RoomId));

        Assert.True(applied);
        Assert.Null(store.CurrentRoomId);
        Assert.Null(store.PlayerId);
        Assert.Null(store.RoomStatus);
        Assert.Null(store.LastGameState);
        Assert.Null(store.LastSnapshotNumber);
        Assert.Null(store.Result);
    }

    [Fact]
    public void SwitchingRoomClearsPreviousGameData()
    {
        ClientGameStateStore store = CreateJoinedStore();
        Apply(store, new GameStateMessage(CreateGameState(RoomId, 5)));

        Apply(store, new RoomJoinedMessage(OtherRoomId, Guid.NewGuid(), 2));

        Assert.Equal(OtherRoomId, store.CurrentRoomId);
        Assert.Null(store.RoomStatus);
        Assert.Null(store.LastGameState);
        Assert.Null(store.LastSnapshotNumber);
        Assert.Null(store.Result);
    }

    [Fact]
    public void GameOverStoresTerminalSnapshotAndResult()
    {
        ClientGameStateStore store = CreateJoinedStore();
        GameResultDto result = CreateResult();
        GameStateDto gameOver = CreateGameState(
            RoomId,
            snapshotNumber: 12,
            status: "finished",
            result: result);

        bool applied = Apply(store, new GameOverMessage(gameOver));

        Assert.True(applied);
        Assert.Equal(12, store.LastSnapshotNumber);
        Assert.Equal("finished", store.RoomStatus);
        Assert.Equal(result, store.Result);
        Assert.Equal(result, store.LastGameState!.Result);
    }

    [Fact]
    public void GameOverAtSameNumberSupersedesGameStateAndSurvivesStaleSnapshots()
    {
        ClientGameStateStore store = CreateJoinedStore();
        Apply(store, new GameStateMessage(CreateGameState(RoomId, 12, score: 40)));
        GameResultDto result = CreateResult();
        Apply(store, new GameOverMessage(CreateGameState(
            RoomId,
            12,
            score: 50,
            status: "finished",
            result: result)));

        bool staleApplied = Apply(
            store,
            new GameStateMessage(CreateGameState(RoomId, 11, score: 999)));
        bool duplicateApplied = Apply(
            store,
            new GameStateMessage(CreateGameState(RoomId, 12, score: 999)));
        bool staleRoomStateApplied = Apply(
            store,
            new RoomStateMessage(new RoomStateDto(
                RoomId,
                "running",
                11,
                2,
                2,
                new GameResultDto(null, "disconnect", null, true))));

        Assert.False(staleApplied);
        Assert.False(duplicateApplied);
        Assert.False(staleRoomStateApplied);
        Assert.Equal(result, store.Result);
        Assert.Equal("finished", store.RoomStatus);
        Assert.Equal(50, Assert.Single(store.LastGameState!.Players).Score);
    }

    [Fact]
    public void ErrorAndDisconnectAreStoredWithoutThrowing()
    {
        var store = new ClientGameStateStore();
        var error = new ErrorMessage("room_full", "Room is full.");

        Assert.True(Apply(store, error));
        Assert.True(store.Apply(new ConnectionStateChangedEvent(
            NetworkConnectionState.Disconnected,
            "The server closed the connection.")));

        Assert.Equal(error, store.LastServerError);
        Assert.Equal(NetworkConnectionState.Disconnected, store.ConnectionState);
        Assert.Equal("The server closed the connection.", store.LastNetworkError);
    }

    [Fact]
    public void UnknownAndInvalidEventsAreIgnoredSafely()
    {
        var store = new ClientGameStateStore();

        bool pongApplied = Apply(store, new PongMessage(Guid.NewGuid()));
        bool nullApplied = store.Apply(null);
        bool invalidStateApplied = Apply(store, new GameStateMessage(null!));

        Assert.False(pongApplied);
        Assert.False(nullApplied);
        Assert.False(invalidStateApplied);
    }

    [Fact]
    public void PublicStoreApiDoesNotExposeRaylibTypes()
    {
        Type storeType = typeof(ClientGameStateStore);
        Type[] publicApiTypes = storeType
            .GetProperties()
            .Select(property => property.PropertyType)
            .Concat(storeType.GetMethods()
                .Where(method => method.DeclaringType == storeType)
                .SelectMany(method => method.GetParameters().Select(parameter => parameter.ParameterType)
                    .Append(method.ReturnType)))
            .ToArray();

        Assert.DoesNotContain(
            publicApiTypes,
            type => type.Namespace?.StartsWith("Raylib", StringComparison.Ordinal) == true);
    }

    [Fact]
    public void IndependentStoresDoNotShareState()
    {
        var first = new ClientGameStateStore();
        var second = new ClientGameStateStore();

        Apply(first, new RoomJoinedMessage(RoomId, PlayerId, 1));
        Apply(first, new GameStateMessage(CreateGameState(RoomId, 3, score: 80)));
        Apply(second, new RoomJoinedMessage(OtherRoomId, Guid.NewGuid(), 2));

        Assert.Equal(RoomId, first.CurrentRoomId);
        Assert.Equal(80, Assert.Single(first.LastGameState!.Players).Score);
        Assert.Equal(OtherRoomId, second.CurrentRoomId);
        Assert.Null(second.LastGameState);
    }

    private static ClientGameStateStore CreateJoinedStore()
    {
        var store = new ClientGameStateStore();
        Apply(store, new RoomJoinedMessage(RoomId, PlayerId, 1));
        return store;
    }

    private static bool Apply(ClientGameStateStore store, ProtocolMessage message)
    {
        return store.Apply(new MessageReceivedEvent(message));
    }

    private static GameStateDto CreateGameState(
        Guid roomId,
        long snapshotNumber,
        GridPointDto? position = null,
        int score = 10,
        int remainingTimeMilliseconds = 90_000,
        string status = "running",
        GameResultDto? result = null)
    {
        return new GameStateDto(
            roomId,
            status,
            snapshotNumber,
            21,
            21,
            [new GridPointDto(0, 0)],
            [
                new NetworkPlayerDto(
                    PlayerId,
                    position ?? new GridPointDto(2, 1),
                    "right",
                    score,
                    2,
                    false),
            ],
            [new NetworkGhostDto(1, new GridPointDto(10, 10), "left")],
            [new GridPointDto(3, 1), new GridPointDto(4, 1)],
            remainingTimeMilliseconds,
            result);
    }

    private static GameResultDto CreateResult()
    {
        return new GameResultDto(PlayerId, "timeexpired", null, false);
    }
}
