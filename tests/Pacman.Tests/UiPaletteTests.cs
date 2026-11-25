using Pacman.Client;
using Raylib_cs;

namespace Pacman.Tests;

public sealed class UiPaletteTests
{
    [Theory]
    [InlineData(GameEntityColor.PlayerOneYellow, 253, 249, 0)]
    [InlineData(GameEntityColor.PlayerTwoSkyBlue, 102, 191, 255)]
    [InlineData(GameEntityColor.GhostRed, 230, 41, 55)]
    [InlineData(GameEntityColor.GhostPink, 255, 109, 194)]
    [InlineData(GameEntityColor.GhostOrange, 255, 161, 0)]
    public void EntityColorsPreserveExistingAppearanceWithoutGraphicsContext(
        GameEntityColor entity, byte red, byte green, byte blue)
    {
        Assert.Equal(new Color(red, green, blue, (byte)255), UiPalette.FromEntityColor(entity));
    }

    [Fact]
    public void UnknownEntityUsesVisibleFallback()
    {
        Color fallback = UiPalette.FromEntityColor((GameEntityColor)999);

        Assert.Equal(UiPalette.Text, fallback);
        Assert.NotEqual(UiPalette.Background, fallback);
    }

    [Fact]
    public void PlayersAndGhostsRemainDistinguishable()
    {
        Color[] characters = Enum.GetValues<GameEntityColor>()
            .Select(UiPalette.FromEntityColor).ToArray();

        Assert.Equal(characters.Length, characters.Distinct().Count());
        Assert.All(characters, color => Assert.NotEqual(UiPalette.Background, color));
    }

    [Fact]
    public void CoreRolesPreserveExistingColors()
    {
        Assert.Equal(Color.Black, UiPalette.Background);
        Assert.Equal(Color.RayWhite, UiPalette.Text);
        Assert.Equal(Color.LightGray, UiPalette.SecondaryText);
        Assert.Equal(Color.RayWhite, UiPalette.Heading);
        Assert.Equal(Color.Orange, UiPalette.Error);
        Assert.Equal(Color.Yellow, UiPalette.Highlight);
        Assert.Equal(Color.DarkGray, UiPalette.Border);
    }
}
