using System.Numerics;
using Pacman.Client;
using Pacman.Shared;

namespace Pacman.Tests;

public sealed class LocalPlayerHighlightTests
{
    private static readonly Guid One = Guid.Parse("10000000-0000-0000-0000-000000000001");
    private static readonly Guid Two = Guid.Parse("20000000-0000-0000-0000-000000000002");

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MarkerAndHudSelectSameIdRegardlessOfDtoOrder(bool secondPlayer)
    {
        Guid local = secondPlayer ? Two : One;
        var state = State();
        foreach (var snapshot in new[] { state, state with { Players = state.Players.Reverse().ToArray() } })
        {
            var data = Prepare(snapshot);
            var originalPlayers = data.Players.ToArray();
            var player = Assert.Single(data.Players, candidate => candidate.PlayerId == local);
            var marker = Assert.IsType<LocalPlayerHighlight>(LocalPlayerHighlight.Build(data, local));
            Assert.Equal(new Vector2(player.Body.CenterX, player.Body.CenterY), marker.Center);
            var hud = HudViewModelBuilder.Build(snapshot, local)!;
            Assert.Equal(!secondPlayer, hud.PlayerOne.IsLocalPlayer);
            Assert.Equal(secondPlayer, hud.PlayerTwo.IsLocalPlayer);
            Assert.Equal(local, LocalPlayerHighlight.OrderForDrawing(data.Players, local).Last().PlayerId);
            Assert.Equal(originalPlayers, data.Players);
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void UnknownIdentityNeverHighlightsAnotherPlayer(int kind)
    {
        Guid? local = kind switch { 0 => null, 1 => Guid.Empty, _ => Guid.Parse("30000000-0000-0000-0000-000000000003") };
        var data = Prepare(State());
        Assert.Null(LocalPlayerHighlight.Build(data, local));
        Assert.Equal(data.Players, LocalPlayerHighlight.OrderForDrawing(data.Players, local).ToArray());
        var hud = HudViewModelBuilder.Build(State(), local)!;
        Assert.False(hud.PlayerOne.IsLocalPlayer);
        Assert.False(hud.PlayerTwo.IsLocalPlayer);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(3, true)]
    [InlineData(0, true)]
    public void EliminatedPlayerHasNoMazeMarkerButKeepsOwnHud(int lives, bool eliminated)
    {
        var state = State();
        state = state with { Players = [state.Players[0] with { Lives = lives, IsEliminated = eliminated }, state.Players[1]] };
        Assert.Null(LocalPlayerHighlight.Build(Prepare(state), One));
        Assert.True(HudViewModelBuilder.Build(state, One)!.PlayerOne.IsLocalPlayer);
    }

    [Theory]
    [InlineData(5)]
    [InlineData(100)]
    [InlineData(800)]
    public void MarkerStaysInsideCornerCellsAndOutsideBodyAtAllScales(int size)
    {
        var data = MazeLayoutCalculator.Prepare(State(), new(13.5f, 27.25f, size, size))!;
        foreach (var player in data.Players)
        {
            var marker = LocalPlayerHighlight.Build(data, player.PlayerId)!;
            Assert.True(marker.InnerRadius > player.Body.Radius);
            Assert.True(marker.OuterRadius > marker.InnerRadius);
            Assert.True(marker.OuterRadius < data.Layout.CellSize / 2);
            Assert.True(marker.Center.X - marker.OuterRadius >= data.Layout.Bounds.X);
            Assert.True(marker.Center.Y - marker.OuterRadius >= data.Layout.Bounds.Y);
            Assert.True(marker.Center.X + marker.OuterRadius <= data.Layout.Bounds.X + data.Layout.Bounds.Width);
            Assert.True(marker.Center.Y + marker.OuterRadius <= data.Layout.Bounds.Y + data.Layout.Bounds.Height);
        }
    }

    [Fact]
    public void MarkerFollowsSnapshotAndDisappearsWhenPlayerIsMissing()
    {
        var state = State();
        var before = LocalPlayerHighlight.Build(Prepare(state), One)!;
        var moved = state with { Players = [state.Players[0] with { Position = new(1, 0) }, state.Players[1]] };
        var after = LocalPlayerHighlight.Build(Prepare(moved), One)!;
        Assert.Equal(100, after.Center.X - before.Center.X);
        Assert.Equal(before.Center.Y, after.Center.Y);
        Assert.Null(LocalPlayerHighlight.Build(Prepare(state with { Players = [state.Players[1]] }), One));
        Assert.Null(LocalPlayerHighlight.Build(null, One));
        Assert.Equal(new GridPointDto(0, 0), state.Players[0].Position);
    }

    [Fact]
    public void SharedCellDoesNotChangeLocalIdentityOrPlayerColors()
    {
        var state = State();
        state = state with { Players = [state.Players[0], state.Players[1] with { Position = new(0, 0) }] };
        var data = Prepare(state);
        Assert.NotNull(LocalPlayerHighlight.Build(data, Two));
        Assert.Equal(One, LocalPlayerHighlight.OrderForDrawing(data.Players, One).Last().PlayerId);
        Assert.Equal(Two, LocalPlayerHighlight.OrderForDrawing(data.Players, Two).Last().PlayerId);
        Assert.Equal(GameEntityColor.PlayerOneYellow, data.Players[0].Color);
        Assert.Equal(GameEntityColor.PlayerTwoSkyBlue, data.Players[1].Color);
        Assert.True(HudViewModelBuilder.Build(state, Two)!.PlayerTwo.IsLocalPlayer);
    }

    private static MazeRenderData Prepare(GameStateDto state) =>
        MazeLayoutCalculator.Prepare(state, new(0, 0, 300, 300))!;

    private static GameStateDto State() => new(
        Guid.Parse("40000000-0000-0000-0000-000000000004"), "running", 1, 3, 3, [],
        [new(One, new(0, 0), "right", 0, 3, false), new(Two, new(2, 2), "left", 0, 3, false)],
        [], [], 120000, null);
}
