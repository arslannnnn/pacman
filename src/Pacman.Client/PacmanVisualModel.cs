namespace Pacman.Client;

/// <summary>Cosmetic geometry only; position, size and facing come from the server render data.</summary>
public sealed record PacmanVisualModel(
    MazeCircle Body, float FillRadius, float StartAngle, float EndAngle,
    MazeCircle? Eye, GameEntityColor Color)
{
    public static PacmanVisualModel Build(PlayerRenderData player, double animationSeconds)
    {
        float? facing = player.Direction switch
        {
            "right" => 0f,
            "down" => 90f,
            "left" => 180f,
            "up" => 270f,
            _ => null,
        };
        MazeCircle body = player.Body;
        if (facing is null)
            return new(body, body.Radius * 0.88f, 0, 360, null, player.Color);

        // A 0.4-second visual cycle does not predict movement or consume pellets.
        double phase = double.IsFinite(animationSeconds) && animationSeconds >= 0
            ? animationSeconds % 0.4 / 0.4 : 0;
        float halfMouth = (float)(21 - 11 * Math.Cos(phase * 2 * Math.PI));
        (float eyeX, float eyeY) = player.Direction switch
        {
            "left" => (-0.18f, -0.44f),
            "up" => (-0.44f, -0.18f),
            "down" => (0.44f, 0.18f),
            _ => (0.18f, -0.44f),
        };
        var eye = new MazeCircle(body.CenterX + body.Radius * eyeX,
            body.CenterY + body.Radius * eyeY, body.Radius * 0.14f);
        return new(body, body.Radius * 0.88f, facing.Value + halfMouth,
            facing.Value + 360 - halfMouth, eye, player.Color);
    }
}
