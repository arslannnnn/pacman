using Pacman.Client;
using Pacman.Shared;

namespace Pacman.Tests;

public sealed class MazeLayoutCalculatorTests
{
    [Fact]
    public void CalculatePreservesRequestedGridSize()
    {
        MazeLayout layout = RequireLayout(
            MazeLayoutCalculator.Calculate(21, 21, new MazeViewport(0, 0, 420, 420)));

        Assert.Equal(21, layout.Columns);
        Assert.Equal(21, layout.Rows);
        AssertClose(20, layout.CellSize);
        AssertClose(420, layout.Bounds.Width);
        AssertClose(420, layout.Bounds.Height);
    }

    [Fact]
    public void CalculateAlwaysProducesSquareCells()
    {
        MazeLayout layout = RequireLayout(
            MazeLayoutCalculator.Calculate(21, 15, new MazeViewport(10, 20, 500, 300)));
        MazeRectangle cell = layout.GetCellBounds(7, 9);

        AssertClose(layout.CellSize, cell.Width);
        AssertClose(layout.CellSize, cell.Height);
    }

    [Fact]
    public void CalculateCentersMazeInsideViewport()
    {
        var viewport = new MazeViewport(10, 20, 500, 400);
        MazeLayout layout = RequireLayout(MazeLayoutCalculator.Calculate(10, 10, viewport));

        float leftSpace = layout.Bounds.X - viewport.X;
        float rightSpace = viewport.X + viewport.Width - layout.Bounds.X - layout.Bounds.Width;
        float topSpace = layout.Bounds.Y - viewport.Y;
        float bottomSpace = viewport.Y + viewport.Height - layout.Bounds.Y - layout.Bounds.Height;

        AssertClose(leftSpace, rightSpace);
        AssertClose(topSpace, bottomSpace);
    }

    [Fact]
    public void CalculateKeepsMazeInsideViewport()
    {
        var viewport = new MazeViewport(30, 70, 740, 500);
        MazeLayout layout = RequireLayout(MazeLayoutCalculator.Calculate(23, 17, viewport));

        Assert.True(layout.Bounds.X >= viewport.X);
        Assert.True(layout.Bounds.Y >= viewport.Y);
        Assert.True(layout.Bounds.X + layout.Bounds.Width <= viewport.X + viewport.Width + 0.001f);
        Assert.True(layout.Bounds.Y + layout.Bounds.Height <= viewport.Y + viewport.Height + 0.001f);
    }

    [Fact]
    public void FirstCellStartsAtMazeOrigin()
    {
        MazeLayout layout = RequireLayout(
            MazeLayoutCalculator.Calculate(8, 5, new MazeViewport(12, 18, 300, 200)));
        MazeRectangle first = layout.GetCellBounds(0, 0);

        AssertClose(layout.Bounds.X, first.X);
        AssertClose(layout.Bounds.Y, first.Y);
    }

    [Fact]
    public void LastCellEndsAtMazeBoundary()
    {
        MazeLayout layout = RequireLayout(
            MazeLayoutCalculator.Calculate(8, 5, new MazeViewport(12, 18, 300, 200)));
        MazeRectangle last = layout.GetCellBounds(7, 4);

        AssertClose(layout.Bounds.X + layout.Bounds.Width, last.X + last.Width);
        AssertClose(layout.Bounds.Y + layout.Bounds.Height, last.Y + last.Height);
    }

    [Fact]
    public void CalculateSupportsRectangularMaps()
    {
        MazeLayout layout = RequireLayout(
            MazeLayoutCalculator.Calculate(30, 10, new MazeViewport(0, 0, 600, 500)));

        Assert.Equal(30, layout.Columns);
        Assert.Equal(10, layout.Rows);
        AssertClose(20, layout.CellSize);
        AssertClose(600, layout.Bounds.Width);
        AssertClose(200, layout.Bounds.Height);
        AssertClose(150, layout.Bounds.Y);
    }

    [Fact]
    public void PrepareHandlesEmptyAndInvalidState()
    {
        GameStateDto emptyState = CreateState(4, 3);
        var viewport = new MazeViewport(0, 0, 400, 300);

        MazeRenderData? emptyData = MazeLayoutCalculator.Prepare(emptyState, viewport);

        Assert.NotNull(emptyData);
        Assert.Empty(emptyData.Walls);
        Assert.Empty(emptyData.Pellets);
        Assert.Null(MazeLayoutCalculator.Prepare(emptyState with { Width = 0 }, viewport));
        Assert.Null(MazeLayoutCalculator.Prepare(emptyState with { Walls = null! }, viewport));
        Assert.Null(MazeLayoutCalculator.Prepare(null, viewport));
    }

    [Fact]
    public void PreparePlacesPelletsAtTheirCellCenters()
    {
        GameStateDto state = CreateState(
            3,
            2,
            pellets: [new GridPointDto(1, 1)]);

        MazeRenderData data = RequireData(
            MazeLayoutCalculator.Prepare(state, new MazeViewport(0, 0, 300, 200)));
        MazeRectangle cell = data.Layout.GetCellBounds(1, 1);
        MazeCircle pellet = Assert.Single(data.Pellets);

        AssertClose(cell.X + (cell.Width / 2f), pellet.CenterX);
        AssertClose(cell.Y + (cell.Height / 2f), pellet.CenterY);
    }

    [Fact]
    public void PrepareUsesOnlyPelletsFromLatestServerState()
    {
        var retained = new GridPointDto(1, 0);
        var removed = new GridPointDto(2, 0);
        GameStateDto firstState = CreateState(3, 1, pellets: [retained, removed]);
        GameStateDto nextState = firstState with
        {
            SnapshotNumber = 2,
            RemainingPellets = [retained],
        };
        var viewport = new MazeViewport(0, 0, 300, 100);

        MazeRenderData first = RequireData(MazeLayoutCalculator.Prepare(firstState, viewport));
        MazeRenderData next = RequireData(MazeLayoutCalculator.Prepare(nextState, viewport));

        Assert.Equal(2, first.Pellets.Length);
        MazeCircle remainingPellet = Assert.Single(next.Pellets);
        MazeRectangle retainedCell = next.Layout.GetCellBounds(retained.X, retained.Y);
        MazeRectangle removedCell = next.Layout.GetCellBounds(removed.X, removed.Y);
        AssertClose(retainedCell.X + (retainedCell.Width / 2f), remainingPellet.CenterX);
        Assert.NotEqual(removedCell.X + (removedCell.Width / 2f), remainingPellet.CenterX);
    }

    private static GameStateDto CreateState(
        int width,
        int height,
        GridPointDto[]? walls = null,
        GridPointDto[]? pellets = null)
    {
        return new GameStateDto(
            Guid.NewGuid(),
            "running",
            1,
            width,
            height,
            walls ?? [],
            [],
            [],
            pellets ?? [],
            60_000,
            null);
    }

    private static MazeLayout RequireLayout(MazeLayout? layout)
    {
        return Assert.IsType<MazeLayout>(layout);
    }

    private static MazeRenderData RequireData(MazeRenderData? data)
    {
        return Assert.IsType<MazeRenderData>(data);
    }

    private static void AssertClose(float expected, float actual)
    {
        Assert.InRange(actual, expected - 0.001f, expected + 0.001f);
    }
}
