using Raylib_cs;

namespace Pacman.Client;

public static class GhostRenderer
{
    public static void Draw(GhostRenderData ghost)
    {
        GhostVisualModel model = GhostVisualModel.Build(ghost);
        DrawSilhouette(model.Outline, UiPalette.GhostOutline);
        DrawSilhouette(model.Fill, UiPalette.FromEntityColor(model.Color));
        DrawEye(model.LeftEye);
        DrawEye(model.RightEye);
    }

    private static void DrawSilhouette(GhostSilhouette shape, Color color)
    {
        Raylib.DrawCircleSector(new(shape.Head.CenterX, shape.Head.CenterY), shape.Head.Radius, 180, 360, 24, color);
        Raylib.DrawRectangleRec(new(shape.Stem.X, shape.Stem.Y, shape.Stem.Width, shape.Stem.Height), color);
        foreach (MazeCircle scallop in shape.Hem)
            Raylib.DrawCircleSector(new(scallop.CenterX, scallop.CenterY), scallop.Radius, 0, 180, 12, color);
    }

    private static void DrawEye(GhostEye eye)
    {
        Raylib.DrawCircleV(new(eye.White.CenterX, eye.White.CenterY), eye.White.Radius, UiPalette.Eye);
        Raylib.DrawCircleV(new(eye.Pupil.CenterX, eye.Pupil.CenterY), eye.Pupil.Radius, UiPalette.Pupil);
    }
}
