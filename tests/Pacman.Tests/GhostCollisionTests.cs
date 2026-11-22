using Pacman.GameLogic;

namespace Pacman.Tests;

public sealed class GhostCollisionTests
{
    private static readonly string[] VerticalCollisionLayout =
    [
        "#######",
        "#--1--#",
        "#--G--#",
        "#-----#",
        "#--.2-#",
        "#######",
    ];

    [Fact]
    public void GhostEnteringPlayerCellCostsOneLife()
    {
        GameEngine engine = GameEngineTestHelper.CreateStartedEngine(VerticalCollisionLayout);

        GameEngineTestHelper.AdvanceTicks(engine, 5);

        Assert.Equal(2, engine.State.Players[GameEngineTestHelper.PlayerOneId].Lives);
    }

    [Fact]
    public void PlayerEnteringGhostCellCostsOneLife()
    {
        string[] layout =
        [
            "#######",
            "#1G---#",
            "#-----#",
            "#---.2#",
            "#######",
        ];
        GameEngine engine = GameEngineTestHelper.CreateStartedEngine(layout);

        engine.ApplyCommand(new PlayerCommand(GameEngineTestHelper.PlayerOneId, Direction.Right));
        GameEngineTestHelper.AdvanceTicks(engine, 3);

        Assert.Equal(2, engine.State.Players[GameEngineTestHelper.PlayerOneId].Lives);
    }

    [Fact]
    public void PlayerAndGhostSwappingCellsCountsAsCollision()
    {
        var options = new GameEngineOptions
        {
            MovementStepInterval = TimeSpan.FromMilliseconds(250),
        };
        GameEngine engine = GameEngineTestHelper.CreateStartedEngine(
            VerticalCollisionLayout,
            options);
        engine.ApplyCommand(new PlayerCommand(GameEngineTestHelper.PlayerOneId, Direction.Down));

        GameEngineTestHelper.AdvanceTicks(engine, 5);

        Assert.Equal(2, engine.State.Players[GameEngineTestHelper.PlayerOneId].Lives);
    }

    [Fact]
    public void SeveralGhostsCauseAtMostOneLifeLossInOneStep()
    {
        string[] layout =
        [
            "#########",
            "#---#--2#",
            "#--1G---#",
            "#-#G#---#",
            "#-.#----#",
            "#########",
        ];
        GameEngine engine = GameEngineTestHelper.CreateStartedEngine(layout);

        GameEngineTestHelper.AdvanceTicks(engine, 5);

        Assert.Equal(2, engine.State.Players[GameEngineTestHelper.PlayerOneId].Lives);
        Assert.Equal(
            engine.State.Ghosts[0].Position,
            engine.State.Ghosts[1].Position);
    }

    [Fact]
    public void RespawnProtectionPreventsImmediateSecondLifeLoss()
    {
        GameEngine engine = GameEngineTestHelper.CreateStartedEngine(VerticalCollisionLayout);

        GameEngineTestHelper.AdvanceTicks(engine, 5);
        PlayerState player = engine.State.Players[GameEngineTestHelper.PlayerOneId];
        Assert.Equal(2, player.Lives);

        GameEngineTestHelper.AdvanceTicks(engine, 5);

        Assert.Equal(2, player.Lives);
        Assert.True(player.RespawnProtectionRemaining > TimeSpan.Zero);
    }

    [Fact]
    public void EliminatedPlayerCannotMoveCollectAndDoesNotBlockLivingPlayer()
    {
        string[] layout =
        [
            "#######",
            "#1G2--#",
            "#----.#",
            "#######",
        ];
        var options = new GameEngineOptions { InitialLives = 1 };
        GameEngine engine = GameEngineTestHelper.CreateStartedEngine(layout, options);

        engine.ApplyCommand(new PlayerCommand(GameEngineTestHelper.PlayerOneId, Direction.Right));
        GameEngineTestHelper.AdvanceTicks(engine, 3);
        PlayerState eliminated = engine.State.Players[GameEngineTestHelper.PlayerOneId];
        Assert.True(eliminated.IsEliminated);
        Assert.False(engine.ApplyCommand(
            new PlayerCommand(GameEngineTestHelper.PlayerOneId, Direction.Left)));

        GameEngineTestHelper.AdvanceTicks(engine, 2);
        engine.ApplyCommand(new PlayerCommand(GameEngineTestHelper.PlayerTwoId, Direction.Left));
        engine.Tick();

        PlayerState living = engine.State.Players[GameEngineTestHelper.PlayerTwoId];
        Assert.Equal(eliminated.Position, living.Position);
        Assert.Equal(0, eliminated.Score);
    }

    [Fact]
    public void BothPlayersCollidingWithDifferentGhostsCanFinishMatch()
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

        GameEngineTestHelper.AdvanceTicks(engine, 3);

        Assert.All(engine.State.Players.Values, player => Assert.True(player.IsEliminated));
        Assert.Equal(GameStatus.Finished, engine.State.Status);
    }

    [Fact]
    public void TicksAfterFinishedMatchDoNotChangePlayersGhostsOrResult()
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
        GameEngineTestHelper.AdvanceTicks(engine, 3);
        TimeSpan elapsed = engine.State.ElapsedTime;
        GameResult result = engine.State.Result!;
        GridPosition[] playerPositions = engine.State.Players.Values
            .OrderBy(player => player.Id)
            .Select(player => player.Position)
            .ToArray();
        (GridPosition Position, Direction Direction)[] ghostStates = engine.State.Ghosts
            .Select(ghost => (ghost.Position, ghost.Direction))
            .ToArray();

        GameEngineTestHelper.AdvanceTicks(engine, 20);

        Assert.Equal(elapsed, engine.State.ElapsedTime);
        Assert.Same(result, engine.State.Result);
        Assert.Equal(
            playerPositions,
            engine.State.Players.Values.OrderBy(player => player.Id).Select(player => player.Position));
        Assert.Equal(
            ghostStates,
            engine.State.Ghosts.Select(ghost => (ghost.Position, ghost.Direction)));
    }
}
