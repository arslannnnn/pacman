using System.Numerics;

namespace Pacman.Client;

/// <summary>A marker around a visible local player, wholly inside that player's grid cell.</summary>
public sealed record LocalPlayerHighlight(Vector2 Center, float InnerRadius, float OuterRadius)
{
    public static IEnumerable<PlayerRenderData> OrderForDrawing(IEnumerable<PlayerRenderData> players, Guid? localPlayerId) =>
        players.OrderBy(player => localPlayerId is not null && localPlayerId != Guid.Empty && player.PlayerId == localPlayerId);

    public static LocalPlayerHighlight? Build(MazeRenderData? data, Guid? localPlayerId)
    {
        if (data is null || localPlayerId is null || localPlayerId == Guid.Empty)
            return null;

        PlayerRenderData? player = data.Players.FirstOrDefault(player => player.PlayerId == localPlayerId);
        if (player is null)
            return null;

        return new(new(player.Body.CenterX, player.Body.CenterY),
            data.Layout.CellSize * 0.40f, data.Layout.CellSize * 0.46f);
    }
}
