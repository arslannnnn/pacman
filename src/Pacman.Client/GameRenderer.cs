using System.Numerics;
using Pacman.Shared;
using Raylib_cs;

namespace Pacman.Client;

public sealed class GameRenderer
{
    public void Draw(
        GameStateDto state,
        Guid? localPlayerId,
        int screenWidth,
        int screenHeight)
    {
        MazeRenderData? renderData = MazeLayoutCalculator.Prepare(
            state,
            GameScreenLayout.CreateMazeViewport(screenWidth, screenHeight));
        HudViewModel? hud = HudViewModelBuilder.Build(state, localPlayerId);

        if (renderData is not null)
        {
            DrawMaze(renderData);
        }

        if (hud is not null)
        {
            DrawHud(hud, screenWidth);
        }
    }

    public void DrawMatchResult(
        MatchResultViewModel result,
        int screenWidth,
        int screenHeight)
    {
        DrawCenteredText(result.OutcomeText, 80, 40, Color.RayWhite, screenWidth);
        DrawCenteredText(result.WinnerText, 145, 24, Color.LightGray, screenWidth);
        DrawResultPlayer(result.PlayerOne, 210, screenWidth);
        DrawResultPlayer(result.PlayerTwo, 290, screenWidth);
        DrawCenteredText(result.ReasonText, 390, 22, Color.LightGray, screenWidth);
        DrawCenteredText(
            "ENTER: return to lobby   ESC: exit",
            screenHeight - 80,
            20,
            Color.Yellow,
            screenWidth);
    }

    private static void DrawResultPlayer(
        MatchResultPlayerViewModel player,
        int y,
        int screenWidth)
    {
        string local = player.IsLocalPlayer ? " (YOU)" : string.Empty;
        string winner = player.IsWinner ? "  WINNER" : string.Empty;
        string score = player.Score?.ToString() ?? "--";
        string text = $"{player.Slot}{local}   Score: {score}{winner}";
        DrawCenteredText(text, y, 26, ToRaylibColor(player.Color), screenWidth);
    }

    private static void DrawMaze(MazeRenderData renderData)
    {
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

    private static void DrawHud(HudViewModel hud, int screenWidth)
    {
        DrawHudPlayer(hud.PlayerOne, "P1", 20, alignRight: false, screenWidth);
        DrawHudPlayer(hud.PlayerTwo, "P2", 20, alignRight: true, screenWidth);
        DrawCenteredText(hud.Status, 8, 18, Color.LightGray, screenWidth);
        DrawCenteredText(hud.RemainingTime, 32, 24, Color.RayWhite, screenWidth);
        Raylib.DrawLine(
            0,
            (int)GameScreenLayout.HudHeight - 1,
            screenWidth,
            (int)GameScreenLayout.HudHeight - 1,
            Color.DarkGray);
    }

    private static void DrawHudPlayer(
        HudPlayerViewModel player,
        string slot,
        int margin,
        bool alignRight,
        int screenWidth)
    {
        string ownMarker = player.IsLocalPlayer ? " (YOU)" : string.Empty;
        string title = $"{slot}{ownMarker}";
        string score = player.Score?.ToString() ?? "--";
        string lives = player.Lives?.ToString() ?? "--";
        string values = $"Score {score}  Lives {lives}";
        Color color = ToRaylibColor(player.Color);
        int titleX = alignRight
            ? screenWidth - margin - Raylib.MeasureText(title, 18)
            : margin;
        int valuesX = alignRight
            ? screenWidth - margin - Raylib.MeasureText(values, 18)
            : margin;

        Raylib.DrawText(title, titleX, 8, 18, color);
        Raylib.DrawText(values, valuesX, 36, 18, color);
    }

    private static void DrawCenteredText(
        string text,
        int y,
        int fontSize,
        Color color,
        int screenWidth)
    {
        int x = (screenWidth - Raylib.MeasureText(text, fontSize)) / 2;
        Raylib.DrawText(text, x, y, fontSize, color);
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
}
