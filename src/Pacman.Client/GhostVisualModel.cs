namespace Pacman.Client;

public sealed record GhostSilhouette(MazeCircle Head, MazeRectangle Stem, MazeCircle[] Hem);
public readonly record struct GhostEye(MazeCircle White, MazeCircle Pupil);

/// <summary>Read-only drawing geometry; no movement or collision prediction.</summary>
public sealed record GhostVisualModel(
    MazeCircle Body, GhostSilhouette Outline, GhostSilhouette Fill,
    GhostEye LeftEye, GhostEye RightEye, GameEntityColor Color)
{
    public static GhostVisualModel Build(GhostRenderData ghost)
    {
        MazeCircle body = ghost.Body;
        (float dx, float dy) = ghost.Direction switch
        {
            "right" => (1, 0),
            "left" => (-1, 0),
            "up" => (0, -1),
            "down" => (0, 1),
            _ => (0, 0),
        };
        GhostEye Eye(float offsetX)
        {
            var white = new MazeCircle(body.CenterX + body.Radius * offsetX,
                body.CenterY - body.Radius * 0.3f, body.Radius * 0.28f);
            return new(white, new(white.CenterX + dx * body.Radius * 0.11f,
                white.CenterY + dy * body.Radius * 0.11f, body.Radius * 0.12f));
        }

        return new(body, Silhouette(body, 1), Silhouette(body, 0.88f),
            Eye(-0.36f), Eye(0.36f), ghost.Color);
    }

    private static GhostSilhouette Silhouette(MazeCircle body, float scale)
    {
        float radius = body.Radius * scale;
        float top = body.CenterY - radius * 0.15f;
        float hemY = body.CenterY + radius * 0.55f;
        float hemRadius = radius / 3;
        return new(new(body.CenterX, top, radius),
            new(body.CenterX - radius, top, 2 * radius, hemY - top),
            [new(body.CenterX - 2 * hemRadius, hemY, hemRadius),
             new(body.CenterX, hemY, hemRadius),
             new(body.CenterX + 2 * hemRadius, hemY, hemRadius)]);
    }
}
