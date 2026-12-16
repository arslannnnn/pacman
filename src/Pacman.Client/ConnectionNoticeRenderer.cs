using Raylib_cs;

namespace Pacman.Client;

public sealed record ConnectionNoticeLayout(MazeRectangle Panel, int TextX, int TextWidth,
    int TitleY, int DetailY, int HintY, int RestartY)
{
    public static ConnectionNoticeLayout? Create(int width)
    {
        if (width < 320) return null;
        return new(new(UiStyle.Margin, 150, width - 2 * UiStyle.Margin, 154),
            UiStyle.Margin + UiStyle.Gap, width - 2 * (UiStyle.Margin + UiStyle.Gap),
            164, 198, 230, 272);
    }
}

public static class ConnectionNoticeRenderer
{
    public static void Draw(ConnectionNoticeViewModel notice, int width)
    {
        var layout = ConnectionNoticeLayout.Create(width);
        if (layout is null) return;
        var panel = layout.Panel;
        Raylib.DrawRectangleRec(new(panel.X, panel.Y, panel.Width, panel.Height), UiPalette.ConnectionNoticeBackground);
        Raylib.DrawRectangleLinesEx(new(panel.X, panel.Y, panel.Width, panel.Height), 1, UiPalette.Error);
        UiText.Draw(notice.Title, layout.TextX, layout.TitleY, UiStyle.SmallSize, UiPalette.Error, layout.TextWidth);
        UiText.Draw(notice.Detail, layout.TextX, layout.DetailY, UiStyle.CaptionSize, UiPalette.Text, layout.TextWidth);
        UiText.Draw(notice.Hint, layout.TextX, layout.HintY, UiStyle.CaptionSize, UiPalette.SecondaryText, layout.TextWidth);
        UiText.Draw(ConnectionNoticeViewModel.RestartHint, layout.TextX, layout.RestartY,
            UiStyle.CaptionSize, UiPalette.Highlight, layout.TextWidth);
    }
}
