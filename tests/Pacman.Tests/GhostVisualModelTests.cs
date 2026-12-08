using Pacman.Client;
using Pacman.Shared;

namespace Pacman.Tests;

public sealed class GhostVisualModelTests
{
    [Theory]
    [InlineData("right", 1, 0)]
    [InlineData("left", -1, 0)]
    [InlineData("up", 0, -1)]
    [InlineData("down", 0, 1)]
    public void ServerDirectionReachesBothPupils(string direction, int dx, int dy)
    {
        var state = State([new(1, new(1, 1), direction)]);
        var data = MazeLayoutCalculator.Prepare(state, new(0, 0, 300, 300))!;
        var ghost = Assert.Single(data.Ghosts);
        Assert.Equal(direction, ghost.Direction);
        var model = GhostVisualModel.Build(ghost);
        Assert.Equal(ghost.Body, model.Body);
        foreach (var eye in new[] { model.LeftEye, model.RightEye })
        {
            AssertClose(dx * ghost.Body.Radius * 0.11f, eye.Pupil.CenterX - eye.White.CenterX);
            AssertClose(dy * ghost.Body.Radius * 0.11f, eye.Pupil.CenterY - eye.White.CenterY);
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("none")]
    [InlineData("unknown")]
    public void MissingDirectionKeepsPupilsCentered(string? direction)
    {
        var model = GhostVisualModel.Build(Ghost(direction));
        foreach (var eye in new[] { model.LeftEye, model.RightEye })
        {
            Assert.Equal(eye.White.CenterX, eye.Pupil.CenterX);
            Assert.Equal(eye.White.CenterY, eye.Pupil.CenterY);
        }
    }

    [Theory]
    [InlineData(1f)]
    [InlineData(8.33f)]
    [InlineData(35f)]
    public void FeaturesScaleAndStayWithinOriginalFootprint(float radius)
    {
        var ghost = Ghost("down") with { Body = new(12.5f, 20.25f, radius) };
        var model = GhostVisualModel.Build(ghost);
        Assert.Equal(ghost.Body, model.Body);
        var shape = model.Outline;
        Assert.Equal(3, shape.Hem.Length);
        AssertClose(ghost.Body.CenterY - radius * 1.15f, shape.Head.CenterY - shape.Head.Radius);
        AssertClose(shape.Stem.Y + shape.Stem.Height, shape.Hem[0].CenterY);
        AssertClose(shape.Stem.X, shape.Hem[0].CenterX - shape.Hem[0].Radius);
        AssertClose(shape.Stem.X + shape.Stem.Width, shape.Hem[2].CenterX + shape.Hem[2].Radius);
        AssertClose(shape.Hem[0].CenterX + shape.Hem[0].Radius, shape.Hem[1].CenterX - shape.Hem[1].Radius);
        Assert.All(shape.Hem, hem => Assert.True(hem.CenterY + hem.Radius <= ghost.Body.CenterY + radius * 0.9f));
        foreach (var eye in new[] { model.LeftEye, model.RightEye })
        {
            float distance = MathF.Sqrt(MathF.Pow(eye.Pupil.CenterX - eye.White.CenterX, 2)
                + MathF.Pow(eye.Pupil.CenterY - eye.White.CenterY, 2));
            Assert.True(distance + eye.Pupil.Radius < eye.White.Radius);
        }
        Assert.True(model.Fill.Head.Radius < model.Outline.Head.Radius);
    }

    [Fact]
    public void SnapshotChangesApplyImmediatelyWithoutMutatingSource()
    {
        var firstGhost = new NetworkGhostDto(2, new(1, 1), "left");
        var state = State([firstGhost]);
        var viewport = new MazeViewport(0, 0, 300, 300);
        var first = GhostVisualModel.Build(Assert.Single(MazeLayoutCalculator.Prepare(state, viewport)!.Ghosts));
        var next = state with { Ghosts = [firstGhost with { Position = new(2, 1), Direction = "up" }] };
        var second = GhostVisualModel.Build(Assert.Single(MazeLayoutCalculator.Prepare(next, viewport)!.Ghosts));
        Assert.Equal(GameEntityColor.GhostPink, first.Color);
        Assert.Equal(first.Color, second.Color);
        AssertClose(100, second.Body.CenterX - first.Body.CenterX);
        Assert.True(second.LeftEye.Pupil.CenterY < second.LeftEye.White.CenterY);
        Assert.Same(firstGhost, state.Ghosts[0]);
        Assert.Equal("left", state.Ghosts[0].Direction);
        Assert.Empty(MazeLayoutCalculator.Prepare(state with { Ghosts = [] }, viewport)!.Ghosts);
    }

    private static GhostRenderData Ghost(string? direction) =>
        new(1, new(100, 120, 20), GameEntityColor.GhostRed, direction);

    private static GameStateDto State(NetworkGhostDto[] ghosts) =>
        new(Guid.Empty, "running", 1, 3, 3, [], [], ghosts, [], 120000, null);

    private static void AssertClose(float expected, float actual) =>
        Assert.InRange(actual, expected - 0.001f, expected + 0.001f);
}
