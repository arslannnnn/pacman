using Pacman.GameLogic;

namespace Pacman.Tests;

internal static class GameEngineTestHelper
{
    public static readonly Guid PlayerOneId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    public static readonly Guid PlayerTwoId = Guid.Parse("22222222-2222-2222-2222-222222222222");

    public static GameEngine CreateStartedEngine(
        string[] layout,
        GameEngineOptions? options = null)
    {
        var engine = new GameEngine(
            Maze.Parse(layout),
            PlayerOneId,
            PlayerTwoId,
            options);

        Assert.True(engine.Start());
        return engine;
    }

    public static void AdvanceMovementSteps(GameEngine engine, int stepCount = 1)
    {
        int ticksPerStep = (int)(
            TimeSpan.FromMilliseconds(150).Ticks / GameEngine.TickDuration.Ticks);

        AdvanceTicks(engine, ticksPerStep * stepCount);
    }

    public static void AdvanceTicks(GameEngine engine, int tickCount)
    {
        for (int index = 0; index < tickCount; index++)
        {
            engine.Tick();
        }
    }
}
