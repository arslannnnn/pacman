using Pacman.Shared;
using Raylib_cs;

namespace Pacman.Client;

public sealed class GameRenderer
{
    private const float LeftMargin = 30f;
    private const float TopMargin = 70f;
    private const float RightMargin = 30f;
    private const float BottomMargin = 30f;

    public void Draw(GameStateDto state, int screenWidth, int screenHeight)
    {
        MazeRenderData? renderData = MazeLayoutCalculator.Prepare(
            state,
            CreateViewport(screenWidth, screenHeight));

        if (renderData is null)
        {
            return;
        }

        foreach (MazeRectangle wall in renderData.Walls)
        {
            int left = (int)MathF.Floor(wall.X);
            int top = (int)MathF.Floor(wall.Y);
            int right = (int)MathF.Ceiling(wall.X + wall.Width);
            int bottom = (int)MathF.Ceiling(wall.Y + wall.Height);

            Raylib.DrawRectangle(left, top, right - left, bottom - top, Color.Blue);
        }

        foreach (MazeCircle pellet in renderData.Pellets)
        {
            Raylib.DrawCircle(
                (int)MathF.Round(pellet.CenterX),
                (int)MathF.Round(pellet.CenterY),
                pellet.Radius,
                Color.Yellow);
        }
    }

    private static MazeViewport CreateViewport(int screenWidth, int screenHeight)
    {
        return new MazeViewport(
            LeftMargin,
            TopMargin,
            Math.Max(0, screenWidth - LeftMargin - RightMargin),
            Math.Max(0, screenHeight - TopMargin - BottomMargin));
    }
}
