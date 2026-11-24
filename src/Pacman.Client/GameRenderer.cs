using System.Numerics;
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

        foreach (GhostRenderData ghost in renderData.Ghosts)
        {
            DrawGhost(ghost);
        }

        foreach (PlayerRenderData player in renderData.Players)
        {
            DrawPlayer(player);
        }
    }

    private static void DrawPlayer(PlayerRenderData player)
    {
        var center = new Vector2(player.Body.CenterX, player.Body.CenterY);
        Color color = ToRaylibColor(player.Color);

        if (TryGetFacingAngle(player.Direction, out float facingAngle))
        {
            const float halfMouthAngle = 25f;
            Raylib.DrawCircleSector(
                center,
                player.Body.Radius,
                facingAngle + halfMouthAngle,
                facingAngle + 360f - halfMouthAngle,
                32,
                color);
        }
        else
        {
            Raylib.DrawCircle(
                (int)MathF.Round(player.Body.CenterX),
                (int)MathF.Round(player.Body.CenterY),
                player.Body.Radius,
                color);
        }
    }

    private static void DrawGhost(GhostRenderData ghost)
    {
        MazeCircle body = ghost.Body;
        Color color = ToRaylibColor(ghost.Color);
        float headCenterY = body.CenterY - (body.Radius * 0.15f);
        float bodyTop = headCenterY;
        float bodyBottom = body.CenterY + (body.Radius * 0.9f);
        int left = (int)MathF.Floor(body.CenterX - body.Radius);
        int top = (int)MathF.Floor(bodyTop);
        int right = (int)MathF.Ceiling(body.CenterX + body.Radius);
        int bottom = (int)MathF.Ceiling(bodyBottom);

        Raylib.DrawCircle(
            (int)MathF.Round(body.CenterX),
            (int)MathF.Round(headCenterY),
            body.Radius,
            color);
        Raylib.DrawRectangle(left, top, right - left, bottom - top, color);

        float eyeOffsetX = body.Radius * 0.35f;
        float eyeY = body.CenterY - (body.Radius * 0.3f);
        float eyeRadius = body.Radius * 0.18f;
        float pupilRadius = body.Radius * 0.08f;

        DrawEye(body.CenterX - eyeOffsetX, eyeY, eyeRadius, pupilRadius);
        DrawEye(body.CenterX + eyeOffsetX, eyeY, eyeRadius, pupilRadius);
    }

    private static void DrawEye(
        float centerX,
        float centerY,
        float eyeRadius,
        float pupilRadius)
    {
        int x = (int)MathF.Round(centerX);
        int y = (int)MathF.Round(centerY);

        Raylib.DrawCircle(x, y, eyeRadius, Color.RayWhite);
        Raylib.DrawCircle(x, y, pupilRadius, Color.DarkBlue);
    }

    private static bool TryGetFacingAngle(string? direction, out float angle)
    {
        angle = direction switch
        {
            "right" => 0f,
            "down" => 90f,
            "left" => 180f,
            "up" => 270f,
            _ => 0f,
        };

        return direction is "right" or "down" or "left" or "up";
    }

    private static Color ToRaylibColor(GameEntityColor color)
    {
        return color switch
        {
            GameEntityColor.PlayerOneYellow => Color.Yellow,
            GameEntityColor.PlayerTwoSkyBlue => Color.SkyBlue,
            GameEntityColor.GhostRed => Color.Red,
            GameEntityColor.GhostPink => Color.Pink,
            GameEntityColor.GhostOrange => Color.Orange,
            _ => Color.RayWhite,
        };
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
