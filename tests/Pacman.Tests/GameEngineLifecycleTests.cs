using Pacman.GameLogic;

namespace Pacman.Tests;

public sealed class GameEngineLifecycleTests
{
    [Fact]
    public void GhostCollisionCostsOneLife()
    {
        GameEngine engine = CreateGhostCollisionEngine();

        MovePlayerOneIntoGhost(engine);

        Assert.Equal(2, engine.State.Players[GameEngineTestHelper.PlayerOneId].Lives);
    }

    [Fact]
    public void PlayerRespawnsSafelyWithTemporaryProtection()
    {
        GameEngine engine = CreateGhostCollisionEngine();

        MovePlayerOneIntoGhost(engine);

        PlayerState player = engine.State.Players[GameEngineTestHelper.PlayerOneId];
        Assert.Equal(player.StartPosition, player.Position);
        Assert.Equal(Direction.None, player.Direction);
        Assert.True(player.RespawnProtectionRemaining > TimeSpan.Zero);
        Assert.DoesNotContain(
            engine.State.Ghosts,
            ghost => ghost.Position == player.Position);
    }

    [Fact]
    public void CollectingLastPelletFinishesMatchAndSelectsWinner()
    {
        string[] layout =
        [
            "#######",
            "#1.---#",
            "#---G-#",
            "#----2#",
            "#######",
        ];
        GameEngine engine = GameEngineTestHelper.CreateStartedEngine(layout);

        engine.ApplyCommand(new PlayerCommand(GameEngineTestHelper.PlayerOneId, Direction.Right));
        GameEngineTestHelper.AdvanceMovementSteps(engine);

        Assert.Equal(GameStatus.Finished, engine.State.Status);
        Assert.Equal(0, engine.State.RemainingPelletCount);
        Assert.False(engine.State.Result!.IsDraw);
        Assert.Equal(GameEngineTestHelper.PlayerOneId, engine.State.Result.WinnerPlayerId);
        Assert.Equal(GameEndReason.AllPelletsCollected, engine.State.Result.Reason);
    }

    [Fact]
    public void MatchFinishesWhenSimulatedTimeExpiresAndCanEndInDraw()
    {
        var options = new GameEngineOptions
        {
            MatchDuration = TimeSpan.FromMilliseconds(100),
        };
        GameEngine engine = GameEngineTestHelper.CreateStartedEngine(
            CreateTimerLayout(),
            options);

        GameEngineTestHelper.AdvanceTicks(engine, tickCount: 2);

        Assert.Equal(GameStatus.Finished, engine.State.Status);
        Assert.Equal(TimeSpan.FromMilliseconds(100), engine.State.ElapsedTime);
        Assert.True(engine.State.Result!.IsDraw);
        Assert.Null(engine.State.Result.WinnerPlayerId);
        Assert.Equal(GameEndReason.TimeExpired, engine.State.Result.Reason);
    }

    [Fact]
    public void BothPlayersLosingTheirLastLifeFinishesMatch()
    {
        string[] layout =
        [
            "#########",
            "#1G---G2#",
            "#---.---#",
            "#########",
        ];
        var options = new GameEngineOptions { InitialLives = 1 };
        GameEngine engine = GameEngineTestHelper.CreateStartedEngine(layout, options);

        engine.ApplyCommand(new PlayerCommand(GameEngineTestHelper.PlayerOneId, Direction.Right));
        engine.ApplyCommand(new PlayerCommand(GameEngineTestHelper.PlayerTwoId, Direction.Left));
        GameEngineTestHelper.AdvanceMovementSteps(engine);

        Assert.All(engine.State.Players.Values, player => Assert.Equal(0, player.Lives));
        Assert.Equal(GameStatus.Finished, engine.State.Status);
        Assert.True(engine.State.Result!.IsDraw);
    }

    private static GameEngine CreateGhostCollisionEngine()
    {
        string[] layout =
        [
            "#######",
            "#1G---#",
            "#-----#",
            "#-----#",
            "#---.2#",
            "#######",
        ];

        return GameEngineTestHelper.CreateStartedEngine(layout);
    }

    private static string[] CreateTimerLayout()
    {
        return
        [
            "#######",
            "#1..--#",
            "#---G-#",
            "#----2#",
            "#######",
        ];
    }

    private static void MovePlayerOneIntoGhost(GameEngine engine)
    {
        engine.ApplyCommand(new PlayerCommand(GameEngineTestHelper.PlayerOneId, Direction.Right));
        GameEngineTestHelper.AdvanceMovementSteps(engine);
    }
}
