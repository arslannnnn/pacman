using Pacman.GameLogic;

namespace Pacman.Tests;

public sealed class GameEngineMovementTests
{
    private static readonly string[] OpenLayout =
    [
        "#######",
        "#.....#",
        "#..1..#",
        "#.....#",
        "#..G..#",
        "#..2..#",
        "#######",
    ];

    [Fact]
    public void PlayerCannotMoveThroughWall()
    {
        string[] layout =
        [
            "#######",
            "#..1..#",
            "#.....#",
            "#..G..#",
            "#.....#",
            "#..2..#",
            "#######",
        ];
        GameEngine engine = GameEngineTestHelper.CreateStartedEngine(layout);

        engine.ApplyCommand(new PlayerCommand(GameEngineTestHelper.PlayerOneId, Direction.Up));
        GameEngineTestHelper.AdvanceMovementSteps(engine);

        Assert.Equal(
            new GridPosition(3, 1),
            engine.State.Players[GameEngineTestHelper.PlayerOneId].Position);
    }

    [Theory]
    [InlineData(Direction.Up, 3, 1)]
    [InlineData(Direction.Down, 3, 3)]
    [InlineData(Direction.Left, 2, 2)]
    [InlineData(Direction.Right, 4, 2)]
    public void PlayerMovesOneCellInEveryCardinalDirection(
        Direction direction,
        int expectedX,
        int expectedY)
    {
        GameEngine engine = GameEngineTestHelper.CreateStartedEngine(OpenLayout);

        Assert.True(engine.ApplyCommand(
            new PlayerCommand(GameEngineTestHelper.PlayerOneId, direction)));
        GameEngineTestHelper.AdvanceMovementSteps(engine);

        Assert.Equal(
            new GridPosition(expectedX, expectedY),
            engine.State.Players[GameEngineTestHelper.PlayerOneId].Position);
    }

    [Fact]
    public void LastDirectionIsHeldUntilAnotherCommandArrives()
    {
        GameEngine engine = GameEngineTestHelper.CreateStartedEngine(OpenLayout);

        engine.ApplyCommand(new PlayerCommand(GameEngineTestHelper.PlayerOneId, Direction.Right));
        GameEngineTestHelper.AdvanceMovementSteps(engine, stepCount: 2);

        PlayerState player = engine.State.Players[GameEngineTestHelper.PlayerOneId];
        Assert.Equal(Direction.Right, player.Direction);
        Assert.Equal(new GridPosition(5, 2), player.Position);
    }

    [Fact]
    public void UnknownPlayerAndInvalidDirectionDoNotChangeState()
    {
        GameEngine engine = GameEngineTestHelper.CreateStartedEngine(OpenLayout);
        PlayerState player = engine.State.Players[GameEngineTestHelper.PlayerOneId];

        Assert.False(engine.ApplyCommand(new PlayerCommand(Guid.NewGuid(), Direction.Right)));
        Assert.False(engine.ApplyCommand(
            new PlayerCommand(GameEngineTestHelper.PlayerOneId, (Direction)999)));

        Assert.Equal(Direction.None, player.Direction);
        Assert.Equal(player.StartPosition, player.Position);
    }
}
