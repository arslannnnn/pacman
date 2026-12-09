namespace Pacman.Client;

/// <summary>Three non-overlapping panels inside the existing HUD strip.</summary>
public sealed record HudLayout(MazeRectangle PlayerOne, MazeRectangle Timer, MazeRectangle PlayerTwo)
{
    public static HudLayout Create(int screenWidth)
    {
        if (screenWidth <= 0)
            return new(default, default, default);

        float margin = Math.Min(UiStyle.Gap, screenWidth / 12f);
        float gap = Math.Min(UiStyle.Gap, screenWidth / 20f);
        float available = Math.Max(0, screenWidth - 2 * margin - 2 * gap);
        float timerWidth = Math.Min(160, available / 3);
        float playerWidth = (available - timerWidth) / 2;
        const float y = 6;
        float height = GameScreenLayout.HudHeight - 2 * y;
        return new(new(margin, y, playerWidth, height),
            new(margin + playerWidth + gap, y, timerWidth, height),
            new(margin + playerWidth + 2 * gap + timerWidth, y, playerWidth, height));
    }
}
