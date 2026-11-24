using Pacman.Shared;

namespace Pacman.Client;

public readonly record struct MazeViewport(float X, float Y, float Width, float Height);

public readonly record struct MazeRectangle(float X, float Y, float Width, float Height);

public readonly record struct MazeCircle(float CenterX, float CenterY, float Radius);

public enum GameEntityColor
{
    PlayerOneYellow,
    PlayerTwoSkyBlue,
    GhostRed,
    GhostPink,
    GhostOrange,
}

public sealed record PlayerRenderData(
    Guid PlayerId,
    MazeCircle Body,
    string Direction,
    GameEntityColor Color);

public sealed record GhostRenderData(
    int GhostId,
    MazeCircle Body,
    GameEntityColor Color);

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
    MazeCircle[] Pellets,
    GhostRenderData[] Ghosts,
    PlayerRenderData[] Players);

public static class MazeLayoutCalculator
{
    private const float PelletRadiusInCells = 0.14f;
    private const float PlayerRadiusInCells = 0.35f;
    private const float GhostRadiusInCells = 0.34f;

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
            || state.Players is null
            || state.Ghosts is null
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
        GhostRenderData[] ghosts = CreateGhosts(state.Ghosts, layout);
        PlayerRenderData[] players = CreatePlayers(state.Players, layout);

        return new MazeRenderData(layout, walls, pellets, ghosts, players);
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
        return CreateCircle(layout, point, PelletRadiusInCells);
    }

    private static PlayerRenderData[] CreatePlayers(
        NetworkPlayerDto[] players,
        MazeLayout layout)
    {
        Dictionary<Guid, GameEntityColor> colors = players
            .Where(player => player is not null && player.PlayerId != Guid.Empty)
            .Select(player => player.PlayerId)
            .Distinct()
            .Order()
            .Take(2)
            .Select((playerId, index) => new
            {
                PlayerId = playerId,
                Color = index == 0
                    ? GameEntityColor.PlayerOneYellow
                    : GameEntityColor.PlayerTwoSkyBlue,
            })
            .ToDictionary(item => item.PlayerId, item => item.Color);

        return players
            .Where(player => player is not null
                && player.Position is not null
                && player.Lives > 0
                && !player.IsEliminated
                && colors.ContainsKey(player.PlayerId)
                && IsInside(layout, player.Position))
            .Select(player => new PlayerRenderData(
                player.PlayerId,
                CreateCircle(layout, player.Position, PlayerRadiusInCells),
                player.Direction,
                colors[player.PlayerId]))
            .ToArray();
    }

    private static GhostRenderData[] CreateGhosts(
        NetworkGhostDto[] ghosts,
        MazeLayout layout)
    {
        return ghosts
            .Where(ghost => ghost is not null
                && ghost.Position is not null
                && IsInside(layout, ghost.Position))
            .Select(ghost => new GhostRenderData(
                ghost.GhostId,
                CreateCircle(layout, ghost.Position, GhostRadiusInCells),
                GetGhostColor(ghost.GhostId)))
            .ToArray();
    }

    private static MazeCircle CreateCircle(
        MazeLayout layout,
        GridPointDto point,
        float radiusInCells)
    {
        MazeRectangle cell = layout.GetCellBounds(point.X, point.Y);

        return new MazeCircle(
            cell.X + (cell.Width / 2f),
            cell.Y + (cell.Height / 2f),
            layout.CellSize * radiusInCells);
    }

    private static GameEntityColor GetGhostColor(int ghostId)
    {
        return ghostId switch
        {
            1 => GameEntityColor.GhostRed,
            2 => GameEntityColor.GhostPink,
            3 => GameEntityColor.GhostOrange,
            _ => GameEntityColor.GhostRed,
        };
    }
}
