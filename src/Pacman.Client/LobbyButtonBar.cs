namespace Pacman.Client;

/// <summary>Presentation of the existing keyboard actions; no input or networking.</summary>
public static class LobbyButtonBar
{
    public static UiButton[] Create(
        int screenWidth, int screenHeight,
        bool canCreate, bool canRefresh, bool canViewScores, bool canJoin, bool canLeave)
    {
        int y = screenHeight - UiStyle.Gap - UiStyle.CaptionSize - UiStyle.SmallGap - UiButton.Height;
        return
        [
            new("C Create", UiButtonLayout.GetRowBounds(screenWidth, y, 0, 5), canCreate),
            new("R Refresh", UiButtonLayout.GetRowBounds(screenWidth, y, 1, 5), canRefresh),
            new("T Scores", UiButtonLayout.GetRowBounds(screenWidth, y, 2, 5), canViewScores),
            new("Enter Join", UiButtonLayout.GetRowBounds(screenWidth, y, 3, 5), canJoin, canJoin),
            new("L Leave", UiButtonLayout.GetRowBounds(screenWidth, y, 4, 5), canLeave),
        ];
    }
}
