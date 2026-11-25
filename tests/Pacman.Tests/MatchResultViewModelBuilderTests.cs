using Pacman.Client;
using Pacman.Shared;

namespace Pacman.Tests;

public sealed class MatchResultViewModelBuilderTests
{
    private static readonly Guid FirstPlayerId =
        Guid.Parse("10000000-0000-0000-0000-000000000001");
    private static readonly Guid SecondPlayerId =
        Guid.Parse("20000000-0000-0000-0000-000000000002");
    private static readonly Guid RoomId =
        Guid.Parse("30000000-0000-0000-0000-000000000003");

    [Fact]
    public void CurrentPlayerWinUsesServerWinnerId()
    {
        MatchResultViewModel model = Build(
            new GameResultDto(FirstPlayerId, "timeexpired", null, false),
            FirstPlayerId);

        Assert.Equal(LocalMatchOutcome.Win, model.LocalOutcome);
        Assert.Equal("You Win", model.OutcomeText);
        Assert.True(model.PlayerOne.IsWinner);
    }

    [Fact]
    public void CurrentPlayerLossUsesServerWinnerId()
    {
        MatchResultViewModel model = Build(
            new GameResultDto(SecondPlayerId, "timeexpired", null, false),
            FirstPlayerId);

        Assert.Equal(LocalMatchOutcome.Lose, model.LocalOutcome);
        Assert.Equal("You Lose", model.OutcomeText);
    }

    [Fact]
    public void DrawHasNoArtificialWinner()
    {
        MatchResultViewModel model = Build(
            new GameResultDto(null, "timeexpired", null, true),
            FirstPlayerId);

        Assert.Equal(LocalMatchOutcome.Draw, model.LocalOutcome);
        Assert.Equal("Draw", model.OutcomeText);
        Assert.False(model.PlayerOne.IsWinner);
        Assert.False(model.PlayerTwo.IsWinner);
        Assert.Equal("No winner", model.WinnerText);
    }

    [Fact]
    public void DisconnectWinnerMayHaveLowerScore()
    {
        GameStateDto state = CreateFinalState(firstScore: 10, secondScore: 500);
        var result = new GameResultDto(
            FirstPlayerId,
            "disconnect",
            SecondPlayerId,
            false);

        MatchResultViewModel model = MatchResultViewModelBuilder.Build(
            result,
            state,
            FirstPlayerId);

        Assert.True(model.PlayerOne.IsWinner);
        Assert.Equal(10, model.PlayerOne.Score);
        Assert.Equal(500, model.PlayerTwo.Score);
        Assert.True(model.IsTechnicalVictory);
        Assert.Equal("Technical victory: disconnect", model.ReasonText);
    }

    [Fact]
    public void EndReasonIsConvertedToReadableText()
    {
        MatchResultViewModel model = Build(
            new GameResultDto(FirstPlayerId, "allpelletscollected", null, false),
            FirstPlayerId);

        Assert.Equal("Reason: all pellets collected", model.ReasonText);
    }

    [Fact]
    public void BothFinalScoresAreDisplayed()
    {
        MatchResultViewModel model = MatchResultViewModelBuilder.Build(
            new GameResultDto(SecondPlayerId, "timeexpired", null, false),
            CreateFinalState(firstScore: 120, secondScore: 340),
            SecondPlayerId);

        Assert.Equal(120, model.PlayerOne.Score);
        Assert.Equal(340, model.PlayerTwo.Score);
    }

    [Fact]
    public void ColorsDoNotDependOnPlayerArrayOrder()
    {
        GameStateDto state = CreateFinalState() with
        {
            Players = CreateFinalState().Players.Reverse().ToArray(),
        };

        MatchResultViewModel model = MatchResultViewModelBuilder.Build(
            new GameResultDto(FirstPlayerId, "timeexpired", null, false),
            state,
            FirstPlayerId);

        Assert.Equal(FirstPlayerId, model.PlayerOne.PlayerId);
        Assert.Equal(GameEntityColor.PlayerOneYellow, model.PlayerOne.Color);
        Assert.Equal(SecondPlayerId, model.PlayerTwo.PlayerId);
        Assert.Equal(GameEntityColor.PlayerTwoSkyBlue, model.PlayerTwo.Color);
    }

    [Fact]
    public void UnknownLocalPlayerGetsNeutralOutcome()
    {
        MatchResultViewModel model = Build(
            new GameResultDto(FirstPlayerId, "timeexpired", null, false),
            null);
        MatchResultViewModel draw = Build(
            new GameResultDto(null, "timeexpired", null, true),
            null);

        Assert.Equal(LocalMatchOutcome.Neutral, model.LocalOutcome);
        Assert.Equal("Match Finished", model.OutcomeText);
        Assert.Equal(LocalMatchOutcome.Neutral, draw.LocalOutcome);
        Assert.DoesNotContain(
            new[] { model.PlayerOne, model.PlayerTwo },
            player => player.IsLocalPlayer);
    }

    [Fact]
    public void MissingOptionalDataUsesNeutralPlaceholders()
    {
        MatchResultViewModel model = MatchResultViewModelBuilder.Build(null, null, null);

        Assert.Equal(LocalMatchOutcome.Neutral, model.LocalOutcome);
        Assert.Null(model.PlayerOne.Score);
        Assert.Null(model.PlayerTwo.Score);
        Assert.Equal("Winner unavailable", model.WinnerText);
        Assert.Equal("Reason unavailable", model.ReasonText);
    }

    [Fact]
    public void DuplicateGameOverIsIgnored()
    {
        ClientGameStateStore store = CreateJoinedStore();
        GameStateDto first = CreateFinalState(snapshot: 10);
        GameStateDto duplicate = CreateFinalState(snapshot: 11, firstScore: 999);

        Assert.True(Apply(store, new GameOverMessage(first)));
        Assert.False(Apply(store, new GameOverMessage(duplicate)));

        Assert.Equal(10, store.LastSnapshotNumber);
        Assert.Equal(10, Assert.Single(
            store.LastGameState!.Players,
            player => player.PlayerId == FirstPlayerId).Score);
    }

    [Fact]
    public void StaleGameStateCannotRestoreRunningAfterGameOver()
    {
        ClientGameStateStore store = CreateJoinedStore();
        Assert.True(Apply(store, new GameOverMessage(CreateFinalState(snapshot: 10))));

        bool applied = Apply(store, new GameStateMessage(CreateRunningState(snapshot: 11)));

        Assert.False(applied);
        Assert.True(store.HasGameOverReceived);
        Assert.Equal("finished", store.RoomStatus);
    }

    [Fact]
    public void ResultScreenRequiresGameOverMessage()
    {
        ClientGameStateStore store = CreateJoinedStore();
        Assert.True(Apply(store, new GameStateMessage(CreateFinalState(snapshot: 10))));

        Assert.False(store.HasGameOverReceived);

        Assert.True(Apply(store, new GameOverMessage(CreateFinalState(snapshot: 10))));
        Assert.True(store.HasGameOverReceived);
    }

    [Fact]
    public void ClientDisconnectWithoutGameOverDoesNotInventResultScreen()
    {
        ClientGameStateStore store = CreateJoinedStore();
        Assert.True(Apply(store, new GameStateMessage(CreateRunningState(snapshot: 1))));

        Assert.True(store.Apply(new ConnectionStateChangedEvent(
            NetworkConnectionState.Disconnected,
            "Connection closed.")));

        Assert.False(store.HasGameOverReceived);
        Assert.Null(store.Result);
    }

    [Fact]
    public void FinishedMatchCanReturnToLobby()
    {
        ClientGameStateStore store = CreateJoinedStore();
        Assert.True(Apply(store, new GameOverMessage(CreateFinalState())));

        Assert.True(store.ReturnToLobbyAfterFinishedMatch());

        Assert.Null(store.CurrentRoomId);
        Assert.Null(store.PlayerId);
        Assert.Null(store.LastGameState);
        Assert.Null(store.Result);
        Assert.False(store.HasGameOverReceived);
    }

    [Fact]
    public void NewRoomStartsWithoutPreviousResult()
    {
        ClientGameStateStore store = CreateJoinedStore();
        Assert.True(Apply(store, new GameOverMessage(CreateFinalState())));
        Assert.True(store.ReturnToLobbyAfterFinishedMatch());
        Guid nextRoomId = Guid.NewGuid();

        Assert.True(Apply(store, new RoomJoinedMessage(nextRoomId, FirstPlayerId, 1)));

        Assert.Equal(nextRoomId, store.CurrentRoomId);
        Assert.Null(store.Result);
        Assert.Null(store.LastGameState);
        Assert.False(store.HasGameOverReceived);
    }

    private static MatchResultViewModel Build(GameResultDto result, Guid? localPlayerId)
    {
        return MatchResultViewModelBuilder.Build(
            result,
            CreateFinalState(result: result),
            localPlayerId);
    }

    private static ClientGameStateStore CreateJoinedStore()
    {
        var store = new ClientGameStateStore();
        Assert.True(Apply(store, new RoomJoinedMessage(RoomId, FirstPlayerId, 1)));
        return store;
    }

    private static bool Apply(ClientGameStateStore store, ProtocolMessage message)
    {
        return store.Apply(new MessageReceivedEvent(message));
    }

    private static GameStateDto CreateRunningState(long snapshot)
    {
        return CreateFinalState(snapshot: snapshot) with
        {
            Status = "running",
            Result = null,
        };
    }

    private static GameStateDto CreateFinalState(
        long snapshot = 10,
        int firstScore = 10,
        int secondScore = 20,
        GameResultDto? result = null)
    {
        result ??= new GameResultDto(FirstPlayerId, "timeexpired", null, false);

        return new GameStateDto(
            RoomId,
            "finished",
            snapshot,
            21,
            21,
            [],
            [
                new NetworkPlayerDto(
                    FirstPlayerId,
                    new GridPointDto(1, 1),
                    "right",
                    firstScore,
                    2,
                    false),
                new NetworkPlayerDto(
                    SecondPlayerId,
                    new GridPointDto(19, 1),
                    "left",
                    secondScore,
                    1,
                    false),
            ],
            [],
            [],
            0,
            result);
    }
}
