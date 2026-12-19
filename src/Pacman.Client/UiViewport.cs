using System.Numerics;

namespace Pacman.Client;

/// <summary>Maps the existing UI canvas to a resizable window without stretching.</summary>
public sealed record UiViewport(float X, float Y, float Width, float Height, float Scale)
{
    public const int DesignWidth = 800;
    public const int DesignHeight = 600;

    public static UiViewport Create(int windowWidth, int windowHeight)
    {
        if (windowWidth <= 0 || windowHeight <= 0) return new(0, 0, 0, 0, 0);
        float scale = Math.Min(windowWidth / (float)DesignWidth, windowHeight / (float)DesignHeight);
        float width = DesignWidth * scale, height = DesignHeight * scale;
        return new((windowWidth - width) / 2, (windowHeight - height) / 2, width, height, scale);
    }

    public Vector2 ToCanvas(Vector2 pointer)
    {
        if (Scale <= 0 || !float.IsFinite(pointer.X) || !float.IsFinite(pointer.Y)
            || pointer.X < X || pointer.X >= X + Width || pointer.Y < Y || pointer.Y >= Y + Height)
            return new(float.NaN, float.NaN);
        return new((pointer.X - X) / Scale, (pointer.Y - Y) / Scale);
    }
}
