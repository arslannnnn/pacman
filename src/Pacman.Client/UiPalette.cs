using Raylib_cs;

namespace Pacman.Client;

/// <summary>Shared UI colors. Accessing the palette does not initialize Raylib.</summary>
public static class UiPalette
{
    public static readonly Color Background = Color.Black;
    public static readonly Color Text = Color.RayWhite;
    public static readonly Color SecondaryText = Color.LightGray;
    public static readonly Color MutedText = Color.Gray;
    public static readonly Color Heading = Color.RayWhite;
    public static readonly Color AccentHeading = Color.Yellow;
    public static readonly Color Error = Color.Orange;
    public static readonly Color ConnectionNoticeBackground = new(35, 25, 18, 255);
    public static readonly Color Highlight = Color.Yellow;
    public static readonly Color Border = Color.DarkGray;
    public static readonly Color LeaderboardHeader = new(28, 34, 48, 255);
    public static readonly Color LeaderboardRow = new(14, 18, 27, 255);
    public static readonly Color LeaderboardAlternateRow = new(22, 27, 38, 255);
    public static readonly Color LeaderboardFirstPlace = new(38, 34, 16, 255);
    public static readonly Color PlayerOne = Color.Yellow;
    public static readonly Color PlayerTwo = Color.SkyBlue;
    public static readonly Color PlayerOutline = new(45, 50, 65, 255);
    public static readonly Color PlayerEye = new(18, 22, 32, 255);
    public static readonly Color GhostRed = Color.Red;
    public static readonly Color GhostPink = Color.Pink;
    public static readonly Color GhostOrange = Color.Orange;
    public static readonly Color GhostOutline = new(40, 36, 55, 255);
    public static readonly Color Wall = Color.Blue;
    public static readonly Color WallFill = new(12, 24, 70, 255);
    public static readonly Color Pellet = new(255, 230, 175, 255);
    public static readonly Color PelletHalo = new(50, 38, 12, 255);
    public static readonly Color PelletCore = Color.RayWhite;
    public static readonly Color Eye = Color.RayWhite;
    public static readonly Color Pupil = Color.DarkBlue;
    public static readonly Color Win = Color.Green;
    public static readonly Color VictoryPanelBackground = new(14, 36, 26, 255);
    public static readonly Color LossPanelBackground = new(42, 18, 24, 255);
    public static readonly Color DrawPanelBackground = new(38, 34, 16, 255);
    public static readonly Color Loss = Color.Red;
    public static readonly Color Draw = Color.Yellow;
    public static readonly Color ButtonBackground = new(22, 26, 34, 255);
    public static readonly Color ButtonHighlightedBackground = new(45, 42, 18, 255);
    public static readonly Color HudPanelBackground = new(16, 21, 32, 255);
    public static readonly Color HudUrgentBackground = new(46, 27, 15, 255);
    public static readonly Color LocalPlayerMarker = Color.RayWhite;
    public static readonly Color LocalPlayerPanelBackground = new(25, 32, 48, 255);

    public static Color FromEntityColor(GameEntityColor color) => color switch
    {
        GameEntityColor.PlayerOneYellow => PlayerOne,
        GameEntityColor.PlayerTwoSkyBlue => PlayerTwo,
        GameEntityColor.GhostRed => GhostRed,
        GameEntityColor.GhostPink => GhostPink,
        GameEntityColor.GhostOrange => GhostOrange,
        _ => Text,
    };
}
