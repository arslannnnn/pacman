using Pacman.GameLogic;

namespace Pacman.Tests;

public sealed class GhostMovementTests
{
    private static readonly string[] OpenLayout =
    [
        "#######",
        "#1...2#",
        "#.....#",
        "#..G..#",
        "#.....#",
        "#.....#",
        "#######",
    ];

    [Fact]
    public void GhostContinuesForwardAlongOpenCorridor()
    {
        GameEngine engine = GameEngineTestHelper.CreateStartedEngine(OpenLayout);

        GameEngineTestHelper.AdvanceTicks(engine, 10);

        GhostState ghost = Assert.Single(engine.State.Ghosts);
        Assert.Equal(Direction.Up, ghost.Direction);
        Assert.Equal(new GridPosition(3, 1), ghost.Position);
    }

    [Fact]
    public void GhostNeverMovesThroughWall()
    {
        GameEngine engine = GameEngineTestHelper.CreateStartedEngine(CreateBlockedForwardLayout());

        GameEngineTestHelper.AdvanceTicks(engine, 5);

        GhostState ghost = Assert.Single(engine.State.Ghosts);
        Assert.True(engine.State.Maze.IsWalkable(ghost.Position));
        Assert.NotEqual(new GridPosition(3, 0), ghost.Position);
    }

    [Fact]
    public void GhostTurnsByStablePriorityWhenForwardIsBlocked()
    {
        GameEngine engine = GameEngineTestHelper.CreateStartedEngine(CreateBlockedForwardLayout());

        GameEngineTestHelper.AdvanceTicks(engine, 5);

        GhostState ghost = Assert.Single(engine.State.Ghosts);
        Assert.Equal(Direction.Left, ghost.Direction);
        Assert.Equal(new GridPosition(2, 1), ghost.Position);
    }

    [Fact]
    public void GhostCanReverseOutOfDeadEnd()
    {
        string[] layout =
        [
            "#######",
            "#1#-#2#",
            "#--G--#",
            "#-----#",
            "#--.--#",
            "#######",
        ];
        GameEngine engine = GameEngineTestHelper.CreateStartedEngine(layout);

        GameEngineTestHelper.AdvanceTicks(engine, 10);

        GhostState ghost = Assert.Single(engine.State.Ghosts);
        Assert.Equal(Direction.Down, ghost.Direction);
        Assert.Equal(new GridPosition(3, 2), ghost.Position);
    }

    [Fact]
    public void ThreeGhostsUseDifferentIdBasedDirectionPriorities()
    {
        string[] layout =
        [
            "#########",
            "#1-----2#",
            "#-------#",
            "#--GGG--#",
            "#---.---#",
            "#########",
        ];
        GameEngine engine = GameEngineTestHelper.CreateStartedEngine(layout);

        GameEngineTestHelper.AdvanceTicks(engine, 5);

        Assert.Equal(Direction.Up, engine.State.Ghosts.Single(ghost => ghost.Id == 1).Direction);
        Assert.Equal(Direction.Left, engine.State.Ghosts.Single(ghost => ghost.Id == 2).Direction);
        Assert.Equal(Direction.Down, engine.State.Ghosts.Single(ghost => ghost.Id == 3).Direction);
    }

    [Fact]
    public void GhostDoesNotMoveBeforeConfiguredInterval()
    {
        GameEngine engine = GameEngineTestHelper.CreateStartedEngine(OpenLayout);
        GridPosition start = engine.State.Ghosts[0].Position;

        GameEngineTestHelper.AdvanceTicks(engine, 4);
        Assert.Equal(start, engine.State.Ghosts[0].Position);

        engine.Tick();
        Assert.NotEqual(start, engine.State.Ghosts[0].Position);
    }

    [Fact]
    public void GhostMovementIntervalIsConfigurable()
    {
        var options = new GameEngineOptions
        {
            GhostMovementStepInterval = TimeSpan.FromMilliseconds(100),
        };
        GameEngine engine = GameEngineTestHelper.CreateStartedEngine(OpenLayout, options);
        GridPosition start = engine.State.Ghosts[0].Position;

        engine.Tick();
        Assert.Equal(start, engine.State.Ghosts[0].Position);
        engine.Tick();
        Assert.NotEqual(start, engine.State.Ghosts[0].Position);
    }

    [Fact]
    public void GhostMovementIntervalMustBeMultipleOfTickDuration()
    {
        var options = new GameEngineOptions
        {
            GhostMovementStepInterval = TimeSpan.FromMilliseconds(225),
        };

        Assert.Throws<ArgumentOutOfRangeException>(() => new GameEngine(
            Maze.Parse(OpenLayout),
            GameEngineTestHelper.PlayerOneId,
            GameEngineTestHelper.PlayerTwoId,
            options));
    }

    [Fact]
    public void GhostMovementIsRepeatableForIdenticalEngines()
    {
        GameEngine first = GameEngineTestHelper.CreateStartedEngine(OpenLayout);
        GameEngine second = GameEngineTestHelper.CreateStartedEngine(OpenLayout);

        GameEngineTestHelper.AdvanceTicks(first, 30);
        GameEngineTestHelper.AdvanceTicks(second, 30);

        Assert.Equal(first.State.Ghosts[0].Position, second.State.Ghosts[0].Position);
        Assert.Equal(first.State.Ghosts[0].Direction, second.State.Ghosts[0].Direction);
    }

    [Fact]
    public void DifferentEnginesOwnIndependentGhostState()
    {
        Maze maze = Maze.Parse(OpenLayout);
        var first = new GameEngine(
            maze,
            GameEngineTestHelper.PlayerOneId,
            GameEngineTestHelper.PlayerTwoId);
        var second = new GameEngine(
            maze,
            GameEngineTestHelper.PlayerOneId,
            GameEngineTestHelper.PlayerTwoId);
        first.Start();
        second.Start();
        GridPosition secondStart = second.State.Ghosts[0].Position;

        GameEngineTestHelper.AdvanceTicks(first, 5);

        Assert.NotEqual(first.State.Ghosts[0].Position, second.State.Ghosts[0].Position);
        Assert.Equal(secondStart, second.State.Ghosts[0].Position);
        Assert.Equal(Direction.None, second.State.Ghosts[0].Direction);
    }

    private static string[] CreateBlockedForwardLayout()
    {
        return
        [
            "#######",
            "#1-G-2#",
            "#.....#",
            "#.....#",
            "#..-..#",
            "#######",
        ];
    }
}
