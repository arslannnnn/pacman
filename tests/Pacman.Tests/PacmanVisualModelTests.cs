using Pacman.Client;

namespace Pacman.Tests;

public sealed class PacmanVisualModelTests
{
    [Theory]
    [InlineData("right", 0, 0.18f, -0.44f)]
    [InlineData("down", 90, 0.44f, 0.18f)]
    [InlineData("left", 180, -0.18f, -0.44f)]
    [InlineData("up", 270, -0.44f, -0.18f)]
    public void FacingAndEyeFollowServerDirection(string direction, float facing, float eyeX, float eyeY)
    {
        var model = PacmanVisualModel.Build(Player(direction), 0);
        Assert.Equal(facing + 10, model.StartAngle);
        Assert.Equal(facing + 350, model.EndAngle);
        Assert.Equal(new MazeCircle(100 + 20 * eyeX, 120 + 20 * eyeY, 20 * 0.14f), model.Eye);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("unknown")]
    public void MissingDirectionKeepsNeutralCircle(string? direction)
    {
        var model = PacmanVisualModel.Build(Player(direction), 0.2);
        Assert.Null(model.Eye);
        Assert.Equal(0, model.StartAngle);
        Assert.Equal(360, model.EndAngle);
    }

    [Fact]
    public void MouthCyclesSmoothlyWithinBoundsWithoutChangingPositionOrColor()
    {
        var player = Player("right");
        for (int i = 0; i <= 80; i++)
        {
            var model = PacmanVisualModel.Build(player, i * 0.01);
            Assert.InRange(model.StartAngle, 10, 32);
            Assert.InRange(model.EndAngle, 328, 350);
            Assert.Equal(player.Body, model.Body);
            Assert.Equal(player.Color, model.Color);
        }
        Assert.Equal(10, PacmanVisualModel.Build(player, 0).StartAngle);
        Assert.Equal(32, PacmanVisualModel.Build(player, 0.2).StartAngle);
        Assert.Equal(PacmanVisualModel.Build(player, 0), PacmanVisualModel.Build(player, 0.4));
        Assert.InRange(Math.Abs(PacmanVisualModel.Build(player, 0.3999).StartAngle
            - PacmanVisualModel.Build(player, 0.4001).StartAngle), 0, 0.001f);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(-1)]
    public void InvalidClockUsesSafeDeterministicPose(double seconds)
    {
        Assert.Equal(PacmanVisualModel.Build(Player("up"), 0), PacmanVisualModel.Build(Player("up"), seconds));
    }

    [Theory]
    [InlineData(1f)]
    [InlineData(8.33f)]
    [InlineData(35f)]
    public void EyeAndFillStayInsideOriginalBodyAtDifferentScales(float radius)
    {
        foreach (string direction in new[] { "right", "left", "up", "down" })
        {
            var model = PacmanVisualModel.Build(Player(direction) with { Body = new(12.5f, 20.25f, radius) }, 0.2);
            MazeCircle eye = model.Eye!.Value;
            float distance = MathF.Sqrt(MathF.Pow(eye.CenterX - model.Body.CenterX, 2)
                + MathF.Pow(eye.CenterY - model.Body.CenterY, 2));
            Assert.True(distance + eye.Radius < model.FillRadius);
            Assert.InRange(model.FillRadius, 0, radius);
            Assert.Equal(radius, model.Body.Radius);
        }
    }

    [Fact]
    public void UpdatedSnapshotTakesEffectImmediatelyAndPlayersKeepTheirColors()
    {
        var original = Player("right");
        var next = original with { Body = new(140, 180, 20), Direction = "up", Color = GameEntityColor.PlayerTwoSkyBlue };
        var first = PacmanVisualModel.Build(original, 1);
        var second = PacmanVisualModel.Build(next, 1);
        Assert.Equal(original.Body, first.Body);
        Assert.Equal(next.Body, second.Body);
        Assert.Equal(next.Color, second.Color);
        Assert.InRange(second.StartAngle, 280, 302);
    }

    private static PlayerRenderData Player(string? direction) =>
        new(Guid.Empty, new(100, 120, 20), direction!, GameEntityColor.PlayerOneYellow);
}
