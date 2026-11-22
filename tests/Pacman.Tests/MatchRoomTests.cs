using Pacman.GameLogic;
using Pacman.Server;

namespace Pacman.Tests;

public sealed class MatchRoomTests
{
    private static readonly Guid FirstParticipant =
        Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid SecondParticipant =
        Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
    private static readonly Guid ThirdParticipant =
        Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc");

    [Fact]
    public void NewRoomIsWaitingAndHasUniqueIdentity()
    {
        Guid roomId = Guid.NewGuid();
        var room = new MatchRoom(roomId);

        MatchRoomSnapshot snapshot = room.GetSnapshot();

        Assert.Equal(roomId, room.RoomId);
        Assert.Equal(MatchRoomStatus.Waiting, snapshot.Status);
        Assert.Empty(snapshot.Participants);
        Assert.Null(snapshot.GameState);
    }

    [Fact]
    public void FirstParticipantOccupiesStableFirstSlot()
    {
        MatchRoom room = CreateRoom();

        Assert.Equal(RoomJoinResult.Joined, room.TryAddParticipant(FirstParticipant));

        ParticipantSnapshot participant = Assert.Single(room.GetSnapshot().Participants);
        Assert.Equal(FirstParticipant, participant.ParticipantId);
        Assert.Equal(FirstParticipant, participant.PlayerId);
        Assert.Equal(1, participant.Slot);
        Assert.Equal(MatchRoomStatus.Waiting, room.Status);
    }

    [Fact]
    public void SecondParticipantStartsMatchAutomatically()
    {
        MatchRoom room = CreateRoom();
        room.TryAddParticipant(FirstParticipant);

        Assert.Equal(RoomJoinResult.Joined, room.TryAddParticipant(SecondParticipant));

        MatchRoomSnapshot snapshot = room.GetSnapshot();
        Assert.Equal(MatchRoomStatus.Running, snapshot.Status);
        Assert.Equal(2, snapshot.Participants.Count);
        Assert.Equal(GameStatus.Running, snapshot.GameState!.Status);
        Assert.Equal(TimeSpan.Zero, snapshot.GameState.ElapsedTime);
    }

    [Fact]
    public void ThirdParticipantIsRejectedFromFullRoom()
    {
        MatchRoom room = CreateRunningRoom();

        Assert.Equal(RoomJoinResult.RoomFull, room.TryAddParticipant(ThirdParticipant));
        Assert.Equal(2, room.ParticipantCount);
    }

    [Fact]
    public void RepeatedJoinOfSameParticipantIsRejected()
    {
        MatchRoom room = CreateRoom();
        room.TryAddParticipant(FirstParticipant);

        Assert.Equal(
            RoomJoinResult.AlreadyJoined,
            room.TryAddParticipant(FirstParticipant));
        Assert.Equal(1, room.ParticipantCount);
    }

    [Fact]
    public void CommandFromUnknownParticipantIsRejected()
    {
        MatchRoom room = CreateRunningRoom();

        Assert.False(room.EnqueueCommand(new RoomInputCommand(ThirdParticipant, Direction.Right)));
    }

    [Fact]
    public void WaitingRoomTicksDoNotAdvanceFutureGameTime()
    {
        MatchRoom room = CreateRoom();
        room.TryAddParticipant(FirstParticipant);

        for (int index = 0; index < 100; index++)
        {
            room.Tick();
        }

        room.TryAddParticipant(SecondParticipant);

        Assert.Equal(TimeSpan.Zero, room.GetSnapshot().GameState!.ElapsedTime);
    }

    [Fact]
    public void FinishedRoomTicksDoNotChangeSnapshot()
    {
        var options = new GameEngineOptions
        {
            MatchDuration = TimeSpan.FromMilliseconds(100),
        };
        MatchRoom room = CreateRunningRoom(options);
        room.Tick();
        room.Tick();
        MatchRoomSnapshot finished = room.GetSnapshot();

        for (int index = 0; index < 20; index++)
        {
            room.Tick();
        }

        MatchRoomSnapshot afterExtraTicks = room.GetSnapshot();
        Assert.Equal(MatchRoomStatus.Finished, finished.Status);
        Assert.Equal(finished.GameState!.ElapsedTime, afterExtraTicks.GameState!.ElapsedTime);
        Assert.Equal(finished.Result, afterExtraTicks.Result);
        Assert.Equal(finished.GameState.Ghosts, afterExtraTicks.GameState.Ghosts);
    }

    [Fact]
    public void ParticipantCanLeaveBeforeMatchStartsAndFreeSlot()
    {
        MatchRoom room = CreateRoom();
        room.TryAddParticipant(FirstParticipant);

        Assert.True(room.RemoveParticipant(FirstParticipant));
        Assert.False(room.RemoveParticipant(FirstParticipant));
        Assert.True(room.IsEmpty);
        Assert.Equal(MatchRoomStatus.Waiting, room.Status);
        Assert.Equal(RoomJoinResult.Joined, room.TryAddParticipant(ThirdParticipant));
    }

    [Fact]
    public void DisconnectDuringRunningMatchCreatesExplicitForfeitResult()
    {
        MatchRoom room = CreateRunningRoom();

        Assert.True(room.RemoveParticipant(FirstParticipant));

        MatchRoomSnapshot snapshot = room.GetSnapshot();
        Assert.Equal(MatchRoomStatus.Finished, snapshot.Status);
        Assert.Equal(GameEndReason.Disconnect, snapshot.Result!.Reason);
        Assert.Equal(FirstParticipant, snapshot.Result.DisconnectedPlayerId);
        Assert.Equal(SecondParticipant, snapshot.Result.WinnerPlayerId);
        Assert.False(snapshot.Result.IsDraw);
        Assert.False(room.RemoveParticipant(FirstParticipant));
    }

    [Fact]
    public async Task ConcurrentCommandsFromBothParticipantsAreAppliedOnTick()
    {
        MatchRoom room = CreateRunningRoom();

        Task<bool> firstCommand = Task.Run(() => room.EnqueueCommand(
            new RoomInputCommand(FirstParticipant, Direction.Right)));
        Task<bool> secondCommand = Task.Run(() => room.EnqueueCommand(
            new RoomInputCommand(SecondParticipant, Direction.Left)));

        Assert.All(await Task.WhenAll(firstCommand, secondCommand), Assert.True);
        room.Tick();
        room.Tick();
        room.Tick();

        MatchRoomSnapshot snapshot = room.GetSnapshot();
        PlayerSnapshot first = snapshot.GameState!.Players.Single(
            player => player.PlayerId == FirstParticipant);
        PlayerSnapshot second = snapshot.GameState.Players.Single(
            player => player.PlayerId == SecondParticipant);
        Assert.Equal(new GridPosition(2, 1), first.Position);
        Assert.Equal(new GridPosition(18, 1), second.Position);
    }

    [Fact]
    public void NewestPendingDirectionReplacesOlderDirectionWithoutGrowingQueue()
    {
        MatchRoom room = CreateRunningRoom();

        for (int index = 0; index < 1_000; index++)
        {
            Assert.True(room.EnqueueCommand(new RoomInputCommand(
                FirstParticipant,
                Direction.Down)));
        }

        Assert.True(room.EnqueueCommand(new RoomInputCommand(
            FirstParticipant,
            Direction.Right)));
        room.Tick();
        room.Tick();
        room.Tick();

        PlayerSnapshot first = room.GetSnapshot().GameState!.Players.Single(
            player => player.PlayerId == FirstParticipant);
        Assert.Equal(new GridPosition(2, 1), first.Position);
        Assert.Equal(Direction.Right, first.Direction);
    }

    private static MatchRoom CreateRoom(GameEngineOptions? options = null)
    {
        return new MatchRoom(Guid.NewGuid(), Maze.CreateDefault(), options);
    }

    private static MatchRoom CreateRunningRoom(GameEngineOptions? options = null)
    {
        MatchRoom room = CreateRoom(options);
        room.TryAddParticipant(FirstParticipant);
        room.TryAddParticipant(SecondParticipant);
        return room;
    }
}
