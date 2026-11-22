using Pacman.GameLogic;

namespace Pacman.Tests;

public sealed class GameEngineDeterminismTests
{
    private static readonly string[] Layout =
    [
        "#########",
        "#1......#",
        "#.......#",
        "#...G...#",
        "#.......#",
        "#......2#",
        "#########",
    ];

    [Fact]
    public void TwoEngineInstancesOwnIndependentMutableState()
    {
        Maze sharedMaze = Maze.Parse(Layout);
        var first = new GameEngine(
            sharedMaze,
            GameEngineTestHelper.PlayerOneId,
            GameEngineTestHelper.PlayerTwoId);
        var second = new GameEngine(
            sharedMaze,
            GameEngineTestHelper.PlayerOneId,
            GameEngineTestHelper.PlayerTwoId);
        first.Start();
        second.Start();

        first.ApplyCommand(new PlayerCommand(GameEngineTestHelper.PlayerOneId, Direction.Right));
        GameEngineTestHelper.AdvanceMovementSteps(first);

        Assert.NotEqual(
            first.State.Players[GameEngineTestHelper.PlayerOneId].Position,
            second.State.Players[GameEngineTestHelper.PlayerOneId].Position);
        Assert.Equal(10, first.State.Players[GameEngineTestHelper.PlayerOneId].Score);
        Assert.Equal(0, second.State.Players[GameEngineTestHelper.PlayerOneId].Score);
        Assert.False(second.State.Pellets[new GridPosition(2, 1)].IsCollected);
    }

    [Fact]
    public void SameCommandsAndTicksProduceIdenticalState()
    {
        GameEngine first = GameEngineTestHelper.CreateStartedEngine(Layout);
        GameEngine second = GameEngineTestHelper.CreateStartedEngine(Layout);

        ApplyToBoth(first, second, GameEngineTestHelper.PlayerOneId, Direction.Right);
        ApplyToBoth(first, second, GameEngineTestHelper.PlayerTwoId, Direction.Left);
        AdvanceBoth(first, second, 6);
        ApplyToBoth(first, second, GameEngineTestHelper.PlayerOneId, Direction.Down);
        ApplyToBoth(first, second, GameEngineTestHelper.PlayerTwoId, Direction.Up);
        AdvanceBoth(first, second, 9);
        ApplyToBoth(first, second, GameEngineTestHelper.PlayerOneId, Direction.Left);
        AdvanceBoth(first, second, 5);

        AssertStatesEqual(first.State, second.State);
    }

    private static void ApplyToBoth(
        GameEngine first,
        GameEngine second,
        Guid playerId,
        Direction direction)
    {
        var command = new PlayerCommand(playerId, direction);
        Assert.Equal(first.ApplyCommand(command), second.ApplyCommand(command));
    }

    private static void AdvanceBoth(GameEngine first, GameEngine second, int ticks)
    {
        for (int index = 0; index < ticks; index++)
        {
            first.Tick();
            second.Tick();
        }
    }

    private static void AssertStatesEqual(GameState first, GameState second)
    {
        Assert.Equal(first.Status, second.Status);
        Assert.Equal(first.ElapsedTime, second.ElapsedTime);
        Assert.Equal(first.RemainingPelletCount, second.RemainingPelletCount);
        Assert.Equal(first.Result, second.Result);

        foreach (Guid playerId in first.Players.Keys.Order())
        {
            PlayerState firstPlayer = first.Players[playerId];
            PlayerState secondPlayer = second.Players[playerId];
            Assert.Equal(firstPlayer.Position, secondPlayer.Position);
            Assert.Equal(firstPlayer.Direction, secondPlayer.Direction);
            Assert.Equal(firstPlayer.Lives, secondPlayer.Lives);
            Assert.Equal(firstPlayer.Score, secondPlayer.Score);
            Assert.Equal(
                firstPlayer.RespawnProtectionRemaining,
                secondPlayer.RespawnProtectionRemaining);
        }

        foreach (GridPosition position in first.Pellets.Keys.OrderBy(position => position.Y).ThenBy(position => position.X))
        {
            Assert.Equal(
                first.Pellets[position].IsCollected,
                second.Pellets[position].IsCollected);
        }
    }
}
