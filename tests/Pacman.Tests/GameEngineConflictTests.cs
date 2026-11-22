using Pacman.GameLogic;

namespace Pacman.Tests;

public sealed class GameEngineConflictTests
{
    [Fact]
    public void MovingPlayerCannotEnterStationaryOpponentCell()
    {
        GameEngine engine = CreateAdjacentPlayersEngine();

        engine.ApplyCommand(new PlayerCommand(GameEngineTestHelper.PlayerOneId, Direction.Right));
        GameEngineTestHelper.AdvanceMovementSteps(engine);

        AssertPlayerPositions(engine, new GridPosition(2, 2), new GridPosition(3, 2));
    }

    [Fact]
    public void PlayersCannotSwapPositionsInOneStep()
    {
        GameEngine engine = CreateAdjacentPlayersEngine();

        engine.ApplyCommand(new PlayerCommand(GameEngineTestHelper.PlayerOneId, Direction.Right));
        engine.ApplyCommand(new PlayerCommand(GameEngineTestHelper.PlayerTwoId, Direction.Left));
        GameEngineTestHelper.AdvanceMovementSteps(engine);

        AssertPlayerPositions(engine, new GridPosition(2, 2), new GridPosition(3, 2));
    }

    [Fact]
    public void PlayersEnteringSameCellBothStayAndPelletRemains()
    {
        string[] layout =
        [
            "#######",
            "#.....#",
            "#.1.2.#",
            "#.....#",
            "#..G..#",
            "#.....#",
            "#######",
        ];
        GameEngine engine = GameEngineTestHelper.CreateStartedEngine(layout);
        var contestedPosition = new GridPosition(3, 2);

        engine.ApplyCommand(new PlayerCommand(GameEngineTestHelper.PlayerOneId, Direction.Right));
        engine.ApplyCommand(new PlayerCommand(GameEngineTestHelper.PlayerTwoId, Direction.Left));
        GameEngineTestHelper.AdvanceMovementSteps(engine);

        AssertPlayerPositions(engine, new GridPosition(2, 2), new GridPosition(4, 2));
        Assert.False(engine.State.Pellets[contestedPosition].IsCollected);
    }

    private static GameEngine CreateAdjacentPlayersEngine()
    {
        string[] layout =
        [
            "#######",
            "#.....#",
            "#.12..#",
            "#.....#",
            "#..G..#",
            "#.....#",
            "#######",
        ];

        return GameEngineTestHelper.CreateStartedEngine(layout);
    }

    private static void AssertPlayerPositions(
        GameEngine engine,
        GridPosition playerOnePosition,
        GridPosition playerTwoPosition)
    {
        Assert.Equal(
            playerOnePosition,
            engine.State.Players[GameEngineTestHelper.PlayerOneId].Position);
        Assert.Equal(
            playerTwoPosition,
            engine.State.Players[GameEngineTestHelper.PlayerTwoId].Position);
    }
}
