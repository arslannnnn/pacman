using System.Numerics;
using Raylib_cs;

namespace Pacman.Client;

public static class PacmanRenderer
{
    public static void Draw(PlayerRenderData player, double animationSeconds)
    {
        PacmanVisualModel model = PacmanVisualModel.Build(player, animationSeconds);
        var center = new Vector2(model.Body.CenterX, model.Body.CenterY);
        Color color = UiPalette.FromEntityColor(model.Color);
        if (model.Eye is MazeCircle eye)
        {
            Raylib.DrawCircleSector(center, model.Body.Radius, model.StartAngle, model.EndAngle, 40, UiPalette.PlayerOutline);
            Raylib.DrawCircleSector(center, model.FillRadius, model.StartAngle, model.EndAngle, 40, color);
            Raylib.DrawCircleV(new(eye.CenterX, eye.CenterY), eye.Radius, UiPalette.PlayerEye);
        }
        else
        {
            Raylib.DrawCircleV(center, model.Body.Radius, UiPalette.PlayerOutline);
            Raylib.DrawCircleV(center, model.FillRadius, color);
        }
    }
}
