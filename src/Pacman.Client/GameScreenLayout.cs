namespace Pacman.Client;

public static class GameScreenLayout
{
    public const float HudHeight = 70f;

    private const float LeftMargin = 30f;
    private const float RightMargin = 30f;
    private const float BottomMargin = 30f;

    public static MazeRectangle CreateHudBounds(int screenWidth)
    {
        return new MazeRectangle(0, 0, Math.Max(0, screenWidth), HudHeight);
    }

    public static MazeViewport CreateMazeViewport(int screenWidth, int screenHeight)
    {
        return new MazeViewport(
            LeftMargin,
            HudHeight,
            Math.Max(0, screenWidth - LeftMargin - RightMargin),
            Math.Max(0, screenHeight - HudHeight - BottomMargin));
    }
}
