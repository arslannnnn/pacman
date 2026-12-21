namespace Pacman.Client;

public sealed record MatchResultScreenLayout(
    MazeRectangle Banner, MazeRectangle PlayerOne, MazeRectangle PlayerTwo,
    MazeRectangle Reason, int FooterY)
{
    public static UiButton ReturnButton(int width, int height)
    {
        int buttonWidth = Math.Clamp(width - 2 * UiStyle.Margin, 0, 280);
        return new("Return to lobby (Enter)",
            new((width - buttonWidth) / 2f, height - 80, buttonWidth, UiButton.Height));
    }

    public static MatchResultScreenLayout? Create(LocalMatchOutcome outcome, int width, int height)
    {
        // Keep the existing result renderer as a fallback outside this screen's supported size.
        if (outcome is not (LocalMatchOutcome.Win or LocalMatchOutcome.Lose or LocalMatchOutcome.Draw) || width < 640 || height < 480)
            return null;

        int margin = Math.Min(40, width / 20);
        int top = Math.Min(40, 20 + (height - 480) / 6);
        int contentWidth = width - 2 * margin;
        float cardWidth = (contentWidth - UiStyle.Margin) / 2f;
        int cardY = top + 152;
        int cardHeight = Math.Min(168, height - top - 328);
        return new(new(margin, top, contentWidth, 128),
            new(margin, cardY, cardWidth, cardHeight),
            new(margin + cardWidth + UiStyle.Margin, cardY, cardWidth, cardHeight),
            new(margin, cardY + cardHeight + UiStyle.Margin, contentWidth, 56),
            height - UiStyle.Margin - UiStyle.CaptionSize);
    }
}
