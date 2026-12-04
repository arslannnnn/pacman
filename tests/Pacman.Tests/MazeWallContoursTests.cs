using Pacman.Client;
using Pacman.Shared;

namespace Pacman.Tests;

public sealed class MazeWallContoursTests
{
    [Theory]
    [InlineData(1, 1, 4)]
    [InlineData(2, 1, 6)]
    [InlineData(1, 3, 8)]
    [InlineData(2, 2, 8)]
    public void ConnectedBlocksHaveOnlyExposedEdges(int width, int height, int expected)
    {
        var walls = (from y in Enumerable.Range(0, height)
                     from x in Enumerable.Range(0, width)
                     select new GridPointDto(x, y)).ToArray();
        var edges = MazeWallContours.Create(Prepare(width, height, walls));

        Assert.Equal(expected, edges.Count);
        // No interior seam can be drawn inside a solid rectangular block.
        Assert.All(edges, edge => Assert.True(
            edge.Start.X == edge.End.X && (edge.Start.X == 0 || edge.Start.X == width * 20)
            || edge.Start.Y == edge.End.Y && (edge.Start.Y == 0 || edge.Start.Y == height * 20)));
    }

    [Fact]
    public void SingleWallKeepsExactCellBoundary()
    {
        var edges = MazeWallContours.Create(Prepare(3, 3, [new(1, 1)]));
        Assert.Contains(new(new(20, 20), new(40, 20)), edges);
        Assert.Contains(new(new(40, 20), new(40, 40)), edges);
        Assert.Contains(new(new(20, 40), new(40, 40)), edges);
        Assert.Contains(new(new(20, 20), new(20, 40)), edges);
    }

    [Fact]
    public void InteriorPassageKeepsItsOwnBoundary()
    {
        var walls = (from y in Enumerable.Range(0, 3)
                     from x in Enumerable.Range(0, 3)
                     where x != 1 || y != 1
                     select new GridPointDto(x, y)).ToArray();
        var edges = MazeWallContours.Create(Prepare(3, 3, walls));
        Assert.Equal(16, edges.Count);
        Assert.Contains(new(new(20, 20), new(40, 20)), edges);
        Assert.Contains(new(new(20, 40), new(40, 40)), edges);
    }

    [Fact]
    public void DiagonalWallsRemainSeparate()
    {
        Assert.Equal(8, MazeWallContours.Create(Prepare(2, 2, [new(0, 0), new(1, 1)])).Count);
    }

    [Fact]
    public void EmptyAndDuplicateWallsDoNotCreateExtraEdges()
    {
        Assert.Empty(MazeWallContours.Create(Prepare(2, 2, [])));
        Assert.Equal(4, MazeWallContours.Create(Prepare(2, 2, [new(0, 0), new(0, 0)])).Count);
    }

    [Fact]
    public void FractionalScaleAndOffsetStillRemoveSharedEdges()
    {
        var state = State(3, 2, [new(0, 0), new(1, 0), new(2, 0)]);
        var data = MazeLayoutCalculator.Prepare(state, new(13.25f, 27.5f, 101, 80))!;
        var edges = MazeWallContours.Create(data);
        Assert.Equal(8, edges.Count);
        Assert.All(edges.SelectMany(edge => new[] { edge.Start, edge.End }), point =>
        {
            Assert.InRange(point.X, data.Layout.Bounds.X, data.Layout.Bounds.X + data.Layout.Bounds.Width + 0.001f);
            Assert.InRange(point.Y, data.Layout.Bounds.Y, data.Layout.Bounds.Y + data.Layout.CellSize + 0.001f);
        });
        Assert.Equal(2, edges.Count(edge => edge.Start.X == edge.End.X));
    }

    [Fact]
    public void ContoursFollowLatestSnapshotWithoutChangingRenderData()
    {
        var before = Prepare(2, 2, [new(0, 0), new(1, 0)]);
        var originalWalls = before.Walls.ToArray();
        var originalPellets = before.Pellets.ToArray();
        var after = Prepare(2, 2, [new(0, 0)]);
        Assert.Equal(6, MazeWallContours.Create(before).Count);
        Assert.Equal(4, MazeWallContours.Create(after).Count);
        Assert.Equal(originalWalls, before.Walls);
        Assert.Equal(originalPellets, before.Pellets);
    }

    [Fact]
    public void MazeLayersRemainVisuallyDistinctFromPlayerOne()
    {
        Assert.NotEqual(UiPalette.Wall, UiPalette.WallFill);
        Assert.NotEqual(UiPalette.Background, UiPalette.WallFill);
        Assert.NotEqual(UiPalette.PlayerOne, UiPalette.Pellet);
        Assert.NotEqual(UiPalette.Pellet, UiPalette.PelletHalo);
        Assert.NotEqual(UiPalette.Pellet, UiPalette.PelletCore);
    }

    private static MazeRenderData Prepare(int width, int height, GridPointDto[] walls) =>
        MazeLayoutCalculator.Prepare(State(width, height, walls), new(0, 0, width * 20, height * 20))!;

    private static GameStateDto State(int width, int height, GridPointDto[] walls) =>
        new(Guid.Empty, "running", 1, width, height, walls, [], [], [new(0, 1)], 120000, null);
}
