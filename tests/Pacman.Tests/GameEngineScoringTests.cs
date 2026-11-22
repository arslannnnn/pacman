using Pacman.GameLogic;

namespace Pacman.Tests;

public sealed class GameEngineScoringTests
{
    [Fact]
    public void PlayerCollectsPelletAndReceivesTenPoints()
    {
        GameEngine engine = GameEngineTestHelper.CreateStartedEngine(CreateTwoPelletLayout());
        var pelletPosition = new GridPosition(2, 1);

        engine.ApplyCommand(new PlayerCommand(GameEngineTestHelper.PlayerOneId, Direction.Right));
        GameEngineTestHelper.AdvanceMovementSteps(engine);

        Assert.Equal(10, engine.State.Players[GameEngineTestHelper.PlayerOneId].Score);
        Assert.True(engine.State.Pellets[pelletPosition].IsCollected);
    }

    [Fact]
    public void CollectedPelletCannotBeCollectedTwice()
    {
        GameEngine engine = GameEngineTestHelper.CreateStartedEngine(CreateTwoPelletLayout());

        engine.ApplyCommand(new PlayerCommand(GameEngineTestHelper.PlayerOneId, Direction.Right));
        GameEngineTestHelper.AdvanceMovementSteps(engine);
        engine.ApplyCommand(new PlayerCommand(GameEngineTestHelper.PlayerOneId, Direction.Left));
        GameEngineTestHelper.AdvanceMovementSteps(engine);
        engine.ApplyCommand(new PlayerCommand(GameEngineTestHelper.PlayerOneId, Direction.Right));
        GameEngineTestHelper.AdvanceMovementSteps(engine);

        Assert.Equal(10, engine.State.Players[GameEngineTestHelper.PlayerOneId].Score);
    }

    [Fact]
    public void BothPlayersUseOneSharedPelletPool()
    {
        string[] layout =
        [
            "#########",
            "#1.----2#",
            "#-------#",
            "#---G--.#",
            "#########",
        ];
        var options = new GameEngineOptions
        {
            GhostMovementStepInterval = TimeSpan.FromSeconds(10),
        };
        GameEngine engine = GameEngineTestHelper.CreateStartedEngine(layout, options);
        var sharedPelletPosition = new GridPosition(2, 1);

        engine.ApplyCommand(new PlayerCommand(GameEngineTestHelper.PlayerOneId, Direction.Right));
        GameEngineTestHelper.AdvanceMovementSteps(engine);
        engine.ApplyCommand(new PlayerCommand(GameEngineTestHelper.PlayerOneId, Direction.Down));
        engine.ApplyCommand(new PlayerCommand(GameEngineTestHelper.PlayerTwoId, Direction.Left));
        GameEngineTestHelper.AdvanceMovementSteps(engine);
        engine.ApplyCommand(new PlayerCommand(GameEngineTestHelper.PlayerOneId, Direction.None));
        GameEngineTestHelper.AdvanceMovementSteps(engine, stepCount: 4);

        Assert.True(engine.State.Pellets[sharedPelletPosition].IsCollected);
        Assert.Equal(10, engine.State.Players[GameEngineTestHelper.PlayerOneId].Score);
        Assert.Equal(0, engine.State.Players[GameEngineTestHelper.PlayerTwoId].Score);
        Assert.Equal(
            sharedPelletPosition,
            engine.State.Players[GameEngineTestHelper.PlayerTwoId].Position);
    }

    private static string[] CreateTwoPelletLayout()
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
}
