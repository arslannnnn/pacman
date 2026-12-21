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
            DrawMaze(renderData, Raylib.GetTime(), localPlayerId);
        }

        if (hud is not null)
        {
            HudRenderer.Draw(hud, screenWidth);
        }
    }

    public void DrawMatchResult(
        MatchResultViewModel result,
        int screenWidth,
        int screenHeight,
        Vector2? pointer = null)
    {
        var back = MatchResultScreenLayout.ReturnButton(screenWidth, screenHeight);
        back.Draw(pointer is Vector2 mouse && LobbyPointerInput.Contains(back.Bounds, mouse.X, mouse.Y));
        if (MatchResultScreenRenderer.TryDraw(result, screenWidth, screenHeight))
            return;

        UiText.DrawCentered(result.OutcomeText, 80, UiStyle.TitleSize, UiPalette.Heading, screenWidth);
        UiText.DrawCentered(result.WinnerText, 145, UiStyle.HeadingSize, UiPalette.SecondaryText, screenWidth);
        DrawResultPlayer(result.PlayerOne, 210, screenWidth);
        DrawResultPlayer(result.PlayerTwo, 290, screenWidth);
        UiText.DrawCentered(result.ReasonText, 390, UiStyle.BodySize, UiPalette.SecondaryText, screenWidth);
        UiText.DrawCentered(
            "Esc: exit | F1: help",
            screenHeight - UiStyle.Margin - UiStyle.CaptionSize,
            UiStyle.CaptionSize,
            UiPalette.MutedText,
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
        UiText.DrawCentered(text, y, UiStyle.HeadingSize, UiPalette.FromEntityColor(player.Color), screenWidth);
    }

    private static void DrawMaze(MazeRenderData renderData, double animationSeconds, Guid? localPlayerId)
    {
        foreach (MazeRectangle wall in renderData.Walls)
        {
            int left = (int)MathF.Floor(wall.X);
            int top = (int)MathF.Floor(wall.Y);
            int right = (int)MathF.Ceiling(wall.X + wall.Width);
            int bottom = (int)MathF.Ceiling(wall.Y + wall.Height);

            Raylib.DrawRectangle(left, top, right - left, bottom - top, UiPalette.WallFill);
        }

        float outlineWidth = MathF.Min(2f, renderData.Layout.CellSize * 0.08f);
        foreach (MazeWallEdge edge in MazeWallContours.Create(renderData))
            Raylib.DrawLineEx(edge.Start, edge.End, outlineWidth, UiPalette.Wall);

        foreach (MazeCircle pellet in renderData.Pellets)
        {
            var center = new Vector2(pellet.CenterX, pellet.CenterY);
            Raylib.DrawCircleV(center, pellet.Radius * 1.6f, UiPalette.PelletHalo);
            Raylib.DrawCircleV(center, pellet.Radius, UiPalette.Pellet);
            Raylib.DrawCircleV(center, pellet.Radius * 0.45f, UiPalette.PelletCore);
        }

        foreach (GhostRenderData ghost in renderData.Ghosts)
        {
            GhostRenderer.Draw(ghost);
        }

        foreach (PlayerRenderData player in LocalPlayerHighlight.OrderForDrawing(renderData.Players, localPlayerId))
        {
            PacmanRenderer.Draw(player, animationSeconds);
        }

        if (LocalPlayerHighlight.Build(renderData, localPlayerId) is { } marker)
        {
            // Four separated arcs distinguish the local player without changing their identity color.
            for (int quadrant = 0; quadrant < 4; quadrant++)
                Raylib.DrawRing(marker.Center, marker.InnerRadius, marker.OuterRadius,
                    15 + quadrant * 90, 75 + quadrant * 90, 12, UiPalette.LocalPlayerMarker);
        }
    }
}
