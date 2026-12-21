using System.Globalization;
using Pacman.Shared;
using Raylib_cs;

namespace Pacman.Client;

public static class ChatLayout
{
    public const int Width = UiViewport.DesignWidth - 2 * UiStyle.Margin;
    public const int TextWidth = Width - 2 * UiStyle.Gap;
    public const int NameWidth = 142;
    public const int BodyWidth = TextWidth - NameWidth - UiStyle.Gap;
    public const int InputWidth = TextWidth - 110;

    // Break only between text elements, even in a long word without spaces.
    public static IEnumerable<string> Wrap(string text, int width, Func<string, int> measure)
    {
        int[] starts = StringInfo.ParseCombiningCharacters(text);
        for (int first = 0; first < starts.Length;)
        {
            int low = first, high = starts.Length;
            while (low < high)
            {
                int mid = (low + high + 1) / 2;
                int end = mid == starts.Length ? text.Length : starts[mid];
                if (measure(text[starts[first]..end]) <= width) low = mid;
                else high = mid - 1;
            }

            if (low == first)
            {
                yield return measure("?") <= width ? "?" : "";
                first++;
                continue;
            }

            yield return text[starts[first]..(low == starts.Length ? text.Length : starts[low])];
            first = low;
        }
    }
}

public sealed class ChatRenderer : IDisposable
{
    private const int Size = UiStyle.SmallSize;
    private const int Left = UiStyle.Margin + UiStyle.Gap;
    private readonly Font _font;

    public ChatRenderer()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "assets", "DejaVuSans.ttf");
        int[] glyphs = [.. Enumerable.Range(32, 95), .. Enumerable.Range(160, 96),
            .. Enumerable.Range(0x400, 256), .. Enumerable.Range(0x2010, 24), 0x2116];
        _font = File.Exists(path) ? Raylib.LoadFontEx(path, Size, glyphs, glyphs.Length) : Raylib.GetFontDefault();
        if (!Raylib.IsFontValid(_font)) _font = Raylib.GetFontDefault();
    }

    public void Draw(ClientChatController chat)
    {
        if (!chat.IsOpen)
        {
            string hint = chat.Unread == 0 ? "Y Chat" : $"Y Chat ({chat.Unread})";
            UiText.Draw(hint, UiStyle.Margin, 572, UiStyle.CaptionSize,
                chat.Unread == 0 ? UiPalette.SecondaryText : UiPalette.Highlight, 116);
            return;
        }

        var panel = new Rectangle(UiStyle.Margin, 264, ChatLayout.Width, 300);
        Raylib.DrawRectangleRec(panel, Raylib.Fade(UiPalette.LeaderboardRow, 0.97f));
        Raylib.DrawRectangleLinesEx(panel, 1, UiPalette.PlayerOutline);
        UiText.Draw(chat.Channel == "room" ? "ROOM CHAT" : "LOBBY CHAT",
            Left, 277, UiStyle.BodySize, UiPalette.AccentHeading);
        UiText.Draw("Enter Send   |   Backspace Delete   |   Esc Close", 325, 280,
            UiStyle.CaptionSize, UiPalette.SecondaryText);

        int y = 449;
        foreach (var message in chat.History.Reverse())
        {
            var lines = ChatLayout.Wrap(message.Text, ChatLayout.BodyWidth, Measure).ToArray();
            int top = y - (lines.Length - 1) * 23;
            if (top < 308) break;
            string name = string.Concat(message.SenderName.Select(c =>
                char.IsControl(c) || c is '\u2028' or '\u2029' ? ' ' : c));
            DrawText(UiTextLayout.Fit(name, ChatLayout.NameWidth, Measure), Left, top, UiPalette.PlayerTwo);
            foreach (string line in lines)
            {
                DrawText(line, Left + ChatLayout.NameWidth + UiStyle.Gap, top, UiPalette.Text);
                top += 23;
            }
            y -= lines.Length * 23 + 4;
            if (y < 308) break;
        }
        if (chat.History.Count == 0)
            UiText.Draw("No messages yet.", Left, 315, UiStyle.SmallSize, UiPalette.SecondaryText);

        if (chat.Error is not null)
            UiText.Draw(chat.Error, Left, 478, UiStyle.CaptionSize, UiPalette.Error);
        Raylib.DrawRectangle(Left, 505, ChatLayout.TextWidth, 44, UiPalette.LeaderboardHeader);
        string visible = ChatLayout.Wrap(chat.Input, ChatLayout.InputWidth, Measure).LastOrDefault() ?? "";
        DrawText(visible, Left + 8, 518, UiPalette.Text);
        Raylib.DrawRectangle(Left + 10 + Measure(visible), 516, 2, 22, UiPalette.Highlight);
        UiText.Draw($"{chat.Length}/{ChatText.MaxLength}", Left + ChatLayout.TextWidth - 83, 519,
            UiStyle.CaptionSize, UiPalette.SecondaryText);
    }

    private int Measure(string text) => (int)Math.Ceiling(Raylib.MeasureTextEx(_font, text, Size, 0).X);

    private void DrawText(string text, int x, int y, Color color) =>
        Raylib.DrawTextEx(_font, text, new(x, y), Size, 0, color);

    public void Dispose()
    {
        if (_font.Texture.Id != Raylib.GetFontDefault().Texture.Id)
            Raylib.UnloadFont(_font);
    }
}
