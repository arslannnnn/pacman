using System.Numerics;

namespace Pacman.Client;

public readonly record struct MazeWallEdge(Vector2 Start, Vector2 End);

/// <summary>Exposed wall edges for data prepared by MazeLayoutCalculator; no game state is simulated.</summary>
public static class MazeWallContours
{
    public static IReadOnlyList<MazeWallEdge> Create(MazeRenderData data)
    {
        MazeLayout layout = data.Layout;
        // Compare grid coordinates, not floating-point screen positions, at fractional scales.
        var occupied = data.Walls.Select(wall => (
            X: (int)MathF.Round((wall.X - layout.Bounds.X) / layout.CellSize),
            Y: (int)MathF.Round((wall.Y - layout.Bounds.Y) / layout.CellSize))).ToHashSet();
        var edges = new List<MazeWallEdge>();

        foreach (var (x, y) in occupied)
        {
            MazeRectangle cell = layout.GetCellBounds(x, y);
            var topLeft = new Vector2(cell.X, cell.Y);
            var topRight = new Vector2(cell.X + cell.Width, cell.Y);
            var bottomLeft = new Vector2(cell.X, cell.Y + cell.Height);
            var bottomRight = new Vector2(cell.X + cell.Width, cell.Y + cell.Height);

            if (!occupied.Contains((x, y - 1))) edges.Add(new(topLeft, topRight));
            if (!occupied.Contains((x + 1, y))) edges.Add(new(topRight, bottomRight));
            if (!occupied.Contains((x, y + 1))) edges.Add(new(bottomLeft, bottomRight));
            if (!occupied.Contains((x - 1, y))) edges.Add(new(topLeft, bottomLeft));
        }

        return edges;
    }
}
