using Pacman.Client;
using Pacman.Shared;

namespace Pacman.Tests;

public sealed class HudViewModelBuilderTests
{
    private static readonly Guid PlayerOneId =
        Guid.Parse("10000000-0000-0000-0000-000000000001");
    private static readonly Guid PlayerTwoId =
        Guid.Parse("20000000-0000-0000-0000-000000000002");
    private static readonly Guid RoomId =
        Guid.Parse("30000000-0000-0000-0000-000000000003");

    [Fact]
    public void BuildsScoresForBothPlayers()
    {
        HudViewModel hud = Build(CreateState(
            players:
            [
                CreatePlayer(PlayerOneId, score: 120, lives: 3),
                CreatePlayer(PlayerTwoId, score: 340, lives: 2),
            ]));

        Assert.Equal(120, hud.PlayerOne.Score);
        Assert.Equal(340, hud.PlayerTwo.Score);
        Assert.Equal("Running", hud.Status);
    }

    [Fact]
    public void BuildsLivesForBothPlayers()
    {
        HudViewModel hud = Build(CreateState(
            players:
            [
                CreatePlayer(PlayerOneId, score: 10, lives: 3),
                CreatePlayer(PlayerTwoId, score: 20, lives: 1),
            ]));

        Assert.Equal(3, hud.PlayerOne.Lives);
        Assert.Equal(1, hud.PlayerTwo.Lives);
    }

    [Fact]
    public void PlayerColorsDoNotDependOnDtoOrder()
    {
        NetworkPlayerDto first = CreatePlayer(PlayerOneId, score: 10, lives: 3);
        NetworkPlayerDto second = CreatePlayer(PlayerTwoId, score: 20, lives: 2);

        HudViewModel original = Build(CreateState(players: [first, second]));
        HudViewModel reversed = Build(CreateState(players: [second, first]));

        Assert.Equal(PlayerOneId, original.PlayerOne.PlayerId);
        Assert.Equal(PlayerOneId, reversed.PlayerOne.PlayerId);
        Assert.Equal(GameEntityColor.PlayerOneYellow, reversed.PlayerOne.Color);
        Assert.Equal(PlayerTwoId, original.PlayerTwo.PlayerId);
        Assert.Equal(PlayerTwoId, reversed.PlayerTwo.PlayerId);
        Assert.Equal(GameEntityColor.PlayerTwoSkyBlue, reversed.PlayerTwo.Color);
    }

    [Fact]
    public void MarksPlayerMatchingLocalPlayerId()
    {
        HudViewModel hud = Build(CreateState(), PlayerTwoId);

        Assert.False(hud.PlayerOne.IsLocalPlayer);
        Assert.True(hud.PlayerTwo.IsLocalPlayer);
    }

    [Fact]
    public void DisplaysZeroLivesAsZero()
    {
        HudViewModel hud = Build(CreateState(
            players:
            [
                CreatePlayer(PlayerOneId, score: 50, lives: 0, eliminated: true),
                CreatePlayer(PlayerTwoId, score: 60, lives: 2),
            ]));

        Assert.Equal(0, hud.PlayerOne.Lives);
    }

    [Fact]
    public void MissingOpponentHasNoEliminationMarker()
    {
        var hud = Build(CreateState(players: [CreatePlayer(PlayerOneId, 20, 3)]));
        Assert.False(hud.PlayerTwo.IsEliminated);
        Assert.Equal("LIVES --", hud.PlayerTwo.LivesLabel);
    }

    [Theory]
    [InlineData(0, true, "OUT | LIVES 0")]
    [InlineData(0, false, "OUT | LIVES 0")]
    [InlineData(1, true, "OUT | LIVES 1")]
    [InlineData(1, false, "LIVES 1")]
    [InlineData(-1, false, "LIVES --")]
    public void EliminationLabelFollowsServerPlayerAndPreservesScore(int lives, bool eliminated, string label)
    {
        var state = CreateState(players:
        [
            CreatePlayer(PlayerTwoId, 270, lives, eliminated),
            CreatePlayer(PlayerOneId, 40, 3)
        ]);
        var hud = Build(state, PlayerTwoId);
        Assert.True(hud.PlayerTwo.IsLocalPlayer);
        Assert.Equal(270, hud.PlayerTwo.Score);
        Assert.Equal(label, hud.PlayerTwo.LivesLabel);
        Assert.Equal("LIVES 3", hud.PlayerOne.LivesLabel);
    }

    [Fact]
    public void FormatsRemainingTimeAsMinutesAndSeconds()
    {
        HudViewModel hud = Build(CreateState(remainingTimeMilliseconds: 135_000));

        Assert.Equal("02:15", hud.RemainingTime);
    }

    [Fact]
    public void FormatsZeroRemainingTime()
    {
        Assert.Equal("00:00", HudViewModelBuilder.FormatRemainingTime(0));
    }

    [Fact]
    public void NewSnapshotProducesUpdatedHudValues()
    {
        GameStateDto firstState = CreateState(
            snapshotNumber: 10,
            remainingTimeMilliseconds: 90_000);
        GameStateDto nextState = firstState with
        {
            SnapshotNumber = 11,
            Players =
            [
                CreatePlayer(PlayerOneId, score: 70, lives: 2),
                CreatePlayer(PlayerTwoId, score: 90, lives: 1),
            ],
            RemainingTimeMilliseconds = 89_000,
        };

        HudViewModel first = Build(firstState);
        HudViewModel next = Build(nextState);

        Assert.Equal(0, first.PlayerOne.Score);
        Assert.Equal(70, next.PlayerOne.Score);
        Assert.Equal(2, next.PlayerOne.Lives);
        Assert.Equal("01:30", first.RemainingTime);
        Assert.Equal("01:29", next.RemainingTime);
    }

    [Fact]
    public void HudTimeDoesNotChangeWithoutNewServerState()
    {
        GameStateDto state = CreateState(remainingTimeMilliseconds: 42_123);

        HudViewModel first = Build(state);
        HudViewModel second = Build(state);

        Assert.Equal("00:42", first.RemainingTime);
        Assert.Equal(first, second);
    }

    [Fact]
    public void LobbyHasNoHud()
    {
        Assert.Null(HudViewModelBuilder.Build(null, PlayerOneId));
    }

    [Fact]
    public void WaitingRoomHasNoHud()
    {
        GameStateDto waiting = CreateState() with { Status = "waiting" };

        Assert.Null(HudViewModelBuilder.Build(waiting, PlayerOneId));
    }

    [Fact]
    public void RoomLeftClearsHudSourceData()
    {
        var store = new ClientGameStateStore();
        Assert.True(store.Apply(new MessageReceivedEvent(
            new RoomJoinedMessage(RoomId, PlayerOneId, 1))));
        Assert.True(store.Apply(new MessageReceivedEvent(
            new GameStateMessage(CreateState()))));
        Assert.NotNull(HudViewModelBuilder.Build(store.LastGameState, store.PlayerId));

        Assert.True(store.Apply(new MessageReceivedEvent(new RoomLeftMessage(RoomId))));

        Assert.Null(store.LastGameState);
        Assert.Null(HudViewModelBuilder.Build(store.LastGameState, store.PlayerId));
    }

    [Fact]
    public void MissingOrInvalidValuesUseSafePlaceholders()
    {
        GameStateDto invalidValues = CreateState(remainingTimeMilliseconds: -1) with
        {
            Players = null!,
        };

        HudViewModel hud = Build(invalidValues);

        Assert.Null(hud.PlayerOne.PlayerId);
        Assert.Null(hud.PlayerOne.Score);
        Assert.Null(hud.PlayerOne.Lives);
        Assert.Null(hud.PlayerTwo.PlayerId);
        Assert.Equal("--:--", hud.RemainingTime);
        Assert.Null(HudViewModelBuilder.Build(
            invalidValues with { RoomId = Guid.Empty },
            PlayerOneId));
    }

    [Fact]
    public void HudAreaDoesNotOverlapMazeViewport()
    {
        MazeRectangle hudBounds = GameScreenLayout.CreateHudBounds(800);
        MazeViewport mazeViewport = GameScreenLayout.CreateMazeViewport(800, 600);
        MazeLayout layout = Assert.IsType<MazeLayout>(
            MazeLayoutCalculator.Calculate(21, 21, mazeViewport));

        Assert.True(hudBounds.Y + hudBounds.Height <= mazeViewport.Y);
        Assert.True(hudBounds.Y + hudBounds.Height <= layout.Bounds.Y);
        Assert.True(layout.Bounds.Y + layout.Bounds.Height <= 600);
    }

    [Fact]
    public void PreparingHudAndMazeDoesNotModifyGameStateDto()
    {
        NetworkPlayerDto[] players =
        [
            CreatePlayer(PlayerOneId, score: 120, lives: 3),
            CreatePlayer(PlayerTwoId, score: 340, lives: 2),
        ];
        GameStateDto state = CreateState(players: players);
        NetworkPlayerDto firstPlayer = state.Players[0];

        _ = HudViewModelBuilder.Build(state, PlayerOneId);
        _ = MazeLayoutCalculator.Prepare(
            state,
            GameScreenLayout.CreateMazeViewport(800, 600));

        Assert.Same(players, state.Players);
        Assert.Same(firstPlayer, state.Players[0]);
        Assert.Equal(120, state.Players[0].Score);
        Assert.Equal(180_000, state.RemainingTimeMilliseconds);
    }

    private static HudViewModel Build(GameStateDto state, Guid? localPlayerId = null)
    {
        return Assert.IsType<HudViewModel>(HudViewModelBuilder.Build(state, localPlayerId));
    }

    private static GameStateDto CreateState(
        NetworkPlayerDto[]? players = null,
        long snapshotNumber = 1,
        int remainingTimeMilliseconds = 180_000)
    {
        return new GameStateDto(
            RoomId,
            "running",
            snapshotNumber,
            21,
            21,
            [],
            players ??
            [
                CreatePlayer(PlayerOneId, score: 0, lives: 3),
                CreatePlayer(PlayerTwoId, score: 0, lives: 3),
            ],
            [],
            [],
            remainingTimeMilliseconds,
            null);
    }

    private static NetworkPlayerDto CreatePlayer(
        Guid playerId,
        int score,
        int lives,
        bool eliminated = false)
    {
        return new NetworkPlayerDto(
            playerId,
            new GridPointDto(1, 1),
            "none",
            score,
            lives,
            eliminated);
    }
}
