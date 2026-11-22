using Pacman.GameLogic;
using Pacman.Server;

namespace Pacman.Tests;

public sealed class MatchManagerTests
{
    [Fact]
    public void ManagerCreatesRoomsWithUniqueIdsAndListsStatuses()
    {
        var manager = new MatchManager();

        Assert.True(manager.TryCreateRoom(out Guid firstRoomId));
        Assert.True(manager.TryCreateRoom(out Guid secondRoomId));

        Assert.NotEqual(firstRoomId, secondRoomId);
        Assert.Equal(2, manager.RoomCount);
        Assert.All(manager.GetRooms(), room => Assert.Equal(MatchRoomStatus.Waiting, room.Status));
        Assert.NotNull(manager.GetRoomSnapshot(firstRoomId));
    }

    [Fact]
    public void TwoRoomsOwnIndependentElapsedTimeAndPlayerState()
    {
        var manager = new MatchManager();
        StartedRooms rooms = CreateTwoStartedRooms(manager);

        manager.EnqueueCommand(
            rooms.FirstRoomId,
            new RoomInputCommand(rooms.FirstRoomPlayerOne, Direction.Right));
        Tick(manager, rooms.FirstRoomId, 3);

        MatchRoomSnapshot first = manager.GetRoomSnapshot(rooms.FirstRoomId)!;
        MatchRoomSnapshot second = manager.GetRoomSnapshot(rooms.SecondRoomId)!;
        Assert.Equal(TimeSpan.FromMilliseconds(150), first.GameState!.ElapsedTime);
        Assert.Equal(TimeSpan.Zero, second.GameState!.ElapsedTime);
        Assert.Equal(
            10,
            first.GameState.Players.Single(player => player.PlayerId == rooms.FirstRoomPlayerOne).Score);
        Assert.All(second.GameState.Players, player => Assert.Equal(0, player.Score));
    }

    [Fact]
    public void RoomsHaveIndependentPelletCollections()
    {
        var manager = new MatchManager();
        StartedRooms rooms = CreateTwoStartedRooms(manager);

        manager.EnqueueCommand(
            rooms.FirstRoomId,
            new RoomInputCommand(rooms.FirstRoomPlayerOne, Direction.Right));
        Tick(manager, rooms.FirstRoomId, 3);

        var pelletPosition = new GridPosition(2, 1);
        PelletSnapshot firstPellet = manager.GetRoomSnapshot(rooms.FirstRoomId)!.GameState!.Pellets
            .Single(pellet => pellet.Position == pelletPosition);
        PelletSnapshot secondPellet = manager.GetRoomSnapshot(rooms.SecondRoomId)!.GameState!.Pellets
            .Single(pellet => pellet.Position == pelletPosition);
        Assert.True(firstPellet.IsCollected);
        Assert.False(secondPellet.IsCollected);
    }

    [Fact]
    public void RoomsHaveIndependentGhostMovement()
    {
        var manager = new MatchManager();
        StartedRooms rooms = CreateTwoStartedRooms(manager);
        GhostSnapshot secondStart = manager.GetRoomSnapshot(rooms.SecondRoomId)!.GameState!.Ghosts[0];

        Tick(manager, rooms.FirstRoomId, 5);

        GhostSnapshot firstGhost = manager.GetRoomSnapshot(rooms.FirstRoomId)!.GameState!.Ghosts[0];
        GhostSnapshot secondGhost = manager.GetRoomSnapshot(rooms.SecondRoomId)!.GameState!.Ghosts[0];
        Assert.NotEqual(secondStart.Position, firstGhost.Position);
        Assert.Equal(secondStart, secondGhost);
    }

    [Fact]
    public void EmptyRoomCanBeRemovedSafelyAndRepeatedRemovalReturnsFalse()
    {
        var manager = new MatchManager();
        manager.TryCreateRoom(out Guid roomId);

        Assert.True(manager.TryRemoveEmptyRoom(roomId));
        Assert.False(manager.TryRemoveEmptyRoom(roomId));
        Assert.Null(manager.GetRoomSnapshot(roomId));
    }

    [Fact]
    public void ManagerEnforcesRoomCountLimit()
    {
        var manager = new MatchManager(maximumRooms: 2);

        Assert.True(manager.TryCreateRoom(out _));
        Assert.True(manager.TryCreateRoom(out _));
        Assert.False(manager.TryCreateRoom(out Guid rejectedId));
        Assert.Equal(Guid.Empty, rejectedId);
        Assert.Equal(2, manager.RoomCount);
    }

    [Fact]
    public void ParticipantCannotJoinTwoRoomsAtOnce()
    {
        var manager = new MatchManager();
        manager.TryCreateRoom(out Guid firstRoom);
        manager.TryCreateRoom(out Guid secondRoom);
        Guid participant = Guid.NewGuid();

        Assert.Equal(RoomJoinResult.Joined, manager.JoinRoom(firstRoom, participant));
        Assert.Equal(
            RoomJoinResult.AlreadyInAnotherRoom,
            manager.JoinRoom(secondRoom, participant));
    }

    [Fact]
    public void CommandsCannotCrossRoomBoundary()
    {
        var manager = new MatchManager();
        StartedRooms rooms = CreateTwoStartedRooms(manager);

        Assert.False(manager.EnqueueCommand(
            rooms.SecondRoomId,
            new RoomInputCommand(rooms.FirstRoomPlayerOne, Direction.Right)));
    }

    [Fact]
    public async Task ConcurrentJoinToLastSlotAllowsExactlyOneParticipant()
    {
        var manager = new MatchManager();
        manager.TryCreateRoom(out Guid roomId);
        manager.JoinRoom(roomId, Guid.NewGuid());
        Guid firstCandidate = Guid.NewGuid();
        Guid secondCandidate = Guid.NewGuid();

        Task<RoomJoinResult> firstJoin = Task.Run(
            () => manager.JoinRoom(roomId, firstCandidate));
        Task<RoomJoinResult> secondJoin = Task.Run(
            () => manager.JoinRoom(roomId, secondCandidate));
        RoomJoinResult[] results = await Task.WhenAll(firstJoin, secondJoin);

        Assert.Single(results, result => result == RoomJoinResult.Joined);
        Assert.Single(results, result => result == RoomJoinResult.RoomFull);
        Assert.Equal(2, manager.GetRoomSnapshot(roomId)!.Participants.Count);
    }

    [Fact]
    public async Task SnapshotsRemainConsistentWhileRoomTicks()
    {
        var manager = new MatchManager();
        manager.TryCreateRoom(out Guid roomId);
        manager.JoinRoom(roomId, Guid.NewGuid());
        manager.JoinRoom(roomId, Guid.NewGuid());

        Task ticking = Task.Run(() => Tick(manager, roomId, 200));
        Task reading = Task.Run(() =>
        {
            for (int index = 0; index < 200; index++)
            {
                MatchRoomSnapshot snapshot = manager.GetRoomSnapshot(roomId)!;
                Assert.Equal(2, snapshot.Participants.Count);
                Assert.NotNull(snapshot.GameState);
                Assert.Equal(2, snapshot.GameState.Players.Count);
                Assert.Equal(3, snapshot.GameState.Ghosts.Count);
            }
        });

        await Task.WhenAll(ticking, reading);
    }

    [Fact]
    public void SnapshotCollectionsAreReadOnlyDeepCopies()
    {
        var manager = new MatchManager();
        manager.TryCreateRoom(out Guid roomId);
        Guid firstPlayer = Guid.NewGuid();
        manager.JoinRoom(roomId, firstPlayer);
        manager.JoinRoom(roomId, Guid.NewGuid());
        MatchRoomSnapshot before = manager.GetRoomSnapshot(roomId)!;
        var players = (IList<PlayerSnapshot>)before.GameState!.Players;

        Assert.Throws<NotSupportedException>(() => players[0] = players[0] with
        {
            Score = 999_999,
        });

        manager.EnqueueCommand(
            roomId,
            new RoomInputCommand(firstPlayer, Direction.Right));
        Tick(manager, roomId, 3);
        MatchRoomSnapshot after = manager.GetRoomSnapshot(roomId)!;

        Assert.Equal(TimeSpan.Zero, before.GameState.ElapsedTime);
        Assert.Equal(0, before.GameState.Players.Single(
            player => player.PlayerId == firstPlayer).Score);
        Assert.Equal(10, after.GameState!.Players.Single(
            player => player.PlayerId == firstPlayer).Score);
    }

    [Fact]
    public void FinishedRoomPersistsUntilExplicitCleanupAndReleasesParticipants()
    {
        var manager = new MatchManager();
        manager.TryCreateRoom(out Guid roomId);
        Guid disconnected = Guid.NewGuid();
        Guid winner = Guid.NewGuid();
        manager.JoinRoom(roomId, disconnected);
        manager.JoinRoom(roomId, winner);

        Assert.True(manager.LeaveRoom(disconnected));
        MatchRoomSnapshot finished = manager.GetRoomSnapshot(roomId)!;
        Assert.Equal(GameEndReason.Disconnect, finished.Result!.Reason);
        Assert.Equal(winner, finished.Result.WinnerPlayerId);
        Assert.NotNull(manager.GetRoomSnapshot(roomId));

        Assert.True(manager.TryRemoveFinishedRoom(roomId));
        Assert.False(manager.TryRemoveFinishedRoom(roomId));
        Assert.True(manager.TryCreateRoom(out Guid nextRoom));
        Assert.Equal(RoomJoinResult.Joined, manager.JoinRoom(nextRoom, winner));
    }

    private static StartedRooms CreateTwoStartedRooms(MatchManager manager)
    {
        manager.TryCreateRoom(out Guid firstRoomId);
        manager.TryCreateRoom(out Guid secondRoomId);
        var rooms = new StartedRooms(
            firstRoomId,
            secondRoomId,
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid());
        manager.JoinRoom(firstRoomId, rooms.FirstRoomPlayerOne);
        manager.JoinRoom(firstRoomId, rooms.FirstRoomPlayerTwo);
        manager.JoinRoom(secondRoomId, rooms.SecondRoomPlayerOne);
        manager.JoinRoom(secondRoomId, rooms.SecondRoomPlayerTwo);
        return rooms;
    }

    private static void Tick(MatchManager manager, Guid roomId, int count)
    {
        for (int index = 0; index < count; index++)
        {
            Assert.True(manager.TickRoom(roomId));
        }
    }

    private sealed record StartedRooms(
        Guid FirstRoomId,
        Guid SecondRoomId,
        Guid FirstRoomPlayerOne,
        Guid FirstRoomPlayerTwo,
        Guid SecondRoomPlayerOne,
        Guid SecondRoomPlayerTwo);
}
