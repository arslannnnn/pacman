using Pacman.Shared;

namespace Pacman.Client;

public readonly record struct MazeViewport(float X, float Y, float Width, float Height);

public readonly record struct MazeRectangle(float X, float Y, float Width, float Height);

public readonly record struct MazeCircle(float CenterX, float CenterY, float Radius);

public sealed record MazeLayout(
    int Columns,
    int Rows,
    float CellSize,
    MazeRectangle Bounds)
{
    public MazeRectangle GetCellBounds(int x, int y)
    {
        if (x < 0 || x >= Columns)
        {
            throw new ArgumentOutOfRangeException(
                nameof(x),
                "Cell coordinates must be inside the maze.");
        }

        if (y < 0 || y >= Rows)
        {
            throw new ArgumentOutOfRangeException(
                nameof(y),
                "Cell coordinates must be inside the maze.");
        }

        return new MazeRectangle(
            Bounds.X + (x * CellSize),
            Bounds.Y + (y * CellSize),
            CellSize,
            CellSize);
    }
}

public sealed record MazeRenderData(
    MazeLayout Layout,
    MazeRectangle[] Walls,
    MazeCircle[] Pellets);

public static class MazeLayoutCalculator
{
    private const float PelletRadiusInCells = 0.14f;

    public static MazeLayout? Calculate(int columns, int rows, MazeViewport viewport)
    {
        if (columns <= 0
            || rows <= 0
            || !IsValidViewport(viewport))
        {
            return null;
        }

        float cellSize = MathF.Min(viewport.Width / columns, viewport.Height / rows);

        if (!float.IsFinite(cellSize) || cellSize <= 0)
        {
            return null;
        }

        float mazeWidth = cellSize * columns;
        float mazeHeight = cellSize * rows;
        float mazeX = viewport.X + ((viewport.Width - mazeWidth) / 2f);
        float mazeY = viewport.Y + ((viewport.Height - mazeHeight) / 2f);

        return new MazeLayout(
            columns,
            rows,
            cellSize,
            new MazeRectangle(mazeX, mazeY, mazeWidth, mazeHeight));
    }

    public static MazeRenderData? Prepare(GameStateDto? state, MazeViewport viewport)
    {
        if (state is null
            || state.Walls is null
            || state.RemainingPellets is null)
        {
            return null;
        }

        MazeLayout? layout = Calculate(state.Width, state.Height, viewport);

        if (layout is null)
        {
            return null;
        }

        MazeRectangle[] walls = state.Walls
            .Where(point => point is not null && IsInside(layout, point))
            .Select(point => layout.GetCellBounds(point.X, point.Y))
            .ToArray();
        MazeCircle[] pellets = state.RemainingPellets
            .Where(point => point is not null && IsInside(layout, point))
            .Select(point => CreatePellet(layout, point))
            .ToArray();

        return new MazeRenderData(layout, walls, pellets);
    }

    private static bool IsValidViewport(MazeViewport viewport)
    {
        return float.IsFinite(viewport.X)
            && float.IsFinite(viewport.Y)
            && float.IsFinite(viewport.Width)
            && float.IsFinite(viewport.Height)
            && viewport.Width > 0
            && viewport.Height > 0;
    }

    private static bool IsInside(MazeLayout layout, GridPointDto point)
    {
        return point.X >= 0
            && point.X < layout.Columns
            && point.Y >= 0
            && point.Y < layout.Rows;
    }

    private static MazeCircle CreatePellet(MazeLayout layout, GridPointDto point)
    {
        MazeRectangle cell = layout.GetCellBounds(point.X, point.Y);

        return new MazeCircle(
            cell.X + (cell.Width / 2f),
            cell.Y + (cell.Height / 2f),
            layout.CellSize * PelletRadiusInCells);
    }
}
