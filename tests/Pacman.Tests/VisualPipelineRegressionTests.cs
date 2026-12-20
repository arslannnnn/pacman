using System.Text.Json;
using Pacman.Client;
using Pacman.Shared;

namespace Pacman.Tests;

public sealed class VisualPipelineRegressionTests
{
    private static readonly Guid One = Guid.Parse("10000000-0000-0000-0000-000000000001");
    private static readonly Guid Two = Guid.Parse("20000000-0000-0000-0000-000000000002");

    [Theory]
    [InlineData(1, 1, 740f, 500f)]
    [InlineData(21, 21, 740f, 500f)]
    [InlineData(31, 7, 301.5f, 207.25f)]
    [InlineData(7, 31, 19.5f, 43.75f)]
    public void SnapshotToCharacterGeometryStaysInsideSourceCellsAndDoesNotMutateSnapshot(
        int columns, int rows, float width, float height)
    {
        var state = State(columns, rows);
        string before = JsonSerializer.Serialize(state);
        foreach (string direction in new[] { "up", "down", "left", "right", "unknown" })
        {
            var directed = state with
            {
                Players = state.Players.Select(p => p with { Direction = direction }).ToArray(),
                Ghosts = state.Ghosts.Select(g => g with { Direction = direction }).ToArray(),
            };
            string directedBefore = JsonSerializer.Serialize(directed);
            var data = MazeLayoutCalculator.Prepare(directed, new(30, 70, width, height))!;
            Assert.Equal(directed.Players.Length, data.Players.Length);
            Assert.Equal(directed.Ghosts.Length, data.Ghosts.Length);
            foreach (var player in data.Players)
            {
                var source = directed.Players.Single(p => p.PlayerId == player.PlayerId);
                var cell = data.Layout.GetCellBounds(source.Position.X, source.Position.Y);
                foreach (double time in new[] { 0, 0.1, 0.2, 0.3999, 1000000.1 })
                {
                    var visual = PacmanVisualModel.Build(player, time);
                    Assert.Equal(player.Body, visual.Body);
                    Contains(cell, visual.Body);
                    if (visual.Eye is MazeCircle eye) Contains(cell, eye);
                }
                var marker = LocalPlayerHighlight.Build(data, player.PlayerId)!;
                Contains(cell, new(marker.Center.X, marker.Center.Y, marker.OuterRadius));
            }
            foreach (var ghost in data.Ghosts)
            {
                var source = directed.Ghosts.Single(g => g.GhostId == ghost.GhostId);
                var cell = data.Layout.GetCellBounds(source.Position.X, source.Position.Y);
                var visual = GhostVisualModel.Build(ghost);
                Contains(cell, visual.Outline.Head);
                foreach (var hem in visual.Outline.Hem) Contains(cell, hem);
                Contains(cell, visual.LeftEye.White);
                Contains(cell, visual.RightEye.White);
            }
            _ = MazeWallContours.Create(data);
            _ = LocalPlayerHighlight.OrderForDrawing(data.Players, Two).ToArray();
            Assert.Equal(directedBefore, JsonSerializer.Serialize(directed));
        }
        Assert.Equal(before, JsonSerializer.Serialize(state));
    }

    [Fact]
    public void ChangingPreparedArraysCannotCorruptSnapshotOrNextPreparation()
    {
        var state = State(21, 21);
        string before = JsonSerializer.Serialize(state);
        var viewport = new MazeViewport(30, 70, 740, 500);
        var first = MazeLayoutCalculator.Prepare(state, viewport)!;
        var expected = MazeLayoutCalculator.Prepare(state, viewport)!;
        Assert.NotEmpty(expected.Players);
        Assert.NotEmpty(expected.Ghosts);
        Assert.NotEmpty(expected.Walls);
        Assert.NotEmpty(expected.Pellets);
        Array.Clear(first.Players);
        Array.Clear(first.Ghosts);
        Array.Clear(first.Walls);
        Array.Clear(first.Pellets);
        var next = MazeLayoutCalculator.Prepare(state, viewport)!;
        Assert.Equal(expected.Players, next.Players);
        Assert.Equal(expected.Ghosts, next.Ghosts);
        Assert.Equal(expected.Walls, next.Walls);
        Assert.Equal(expected.Pellets, next.Pellets);
        Assert.Equal(before, JsonSerializer.Serialize(state));
    }

    private static GameStateDto State(int columns, int rows) => new(Guid.Empty, "running", 1, columns, rows,
        [new(0, 0)],
        [new(One, new(0, 0), "right", 120, 3, false), new(Two, new(columns - 1, rows - 1), "left", 80, 2, false)],
        [new(1, new(columns - 1, 0), "up"), new(2, new(0, rows - 1), "down")],
        [new(columns / 2, rows / 2)], 10000, null);

    private static void Contains(MazeRectangle cell, MazeCircle circle)
    {
        const float epsilon = 0.001f;
        Assert.True(float.IsFinite(circle.CenterX) && float.IsFinite(circle.CenterY) && circle.Radius > 0);
        Assert.True(circle.CenterX - circle.Radius >= cell.X - epsilon);
        Assert.True(circle.CenterY - circle.Radius >= cell.Y - epsilon);
        Assert.True(circle.CenterX + circle.Radius <= cell.X + cell.Width + epsilon);
        Assert.True(circle.CenterY + circle.Radius <= cell.Y + cell.Height + epsilon);
    }
}
