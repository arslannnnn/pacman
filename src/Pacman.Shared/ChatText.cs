using System.Globalization;
using System.Text;

namespace Pacman.Shared;

public static class ChatText
{
    public const int MaxLength = 150;

    public static bool IsAllowed(Rune rune) => Rune.GetUnicodeCategory(rune) is not
        (UnicodeCategory.Control or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator);

    public static bool TryNormalize(string? text, out string body)
    {
        body = text?.Trim() ?? string.Empty;
        if (body.Length == 0) return false;
        // Check before trimming so a leading tab or trailing newline is still rejected.
        foreach (Rune rune in text!.EnumerateRunes())
            if (!IsAllowed(rune)) return false;

        return body.EnumerateRunes().Count() <= MaxLength;
    }
}
