using System.Collections.ObjectModel;

namespace Pacman.GameLogic;

public sealed class Maze
{
    private const char WallSymbol = '#';
    private const char PelletSymbol = '.';
    private const char EmptyFloorSymbol = '-';
    private const char PlayerOneSymbol = '1';
    private const char PlayerTwoSymbol = '2';
    private const char GhostSymbol = 'G';

    private static readonly string[] DefaultLayout =
    [
        "#####################",
        "#1.................2#",
        "#..###...###...###..#",
        "#...................#",
        "#.###...#...#...###.#",
        "#...................#",
        "#..#..###...###..#..#",
        "#...................#",
        "#.###.#...G...#.###.#",
        "#...................#",
        "####...#..G..#...####",
        "#...................#",
        "#.###.#...G...#.###.#",
        "#...................#",
        "#..#..###...###..#..#",
        "#...................#",
        "#.###...#...#...###.#",
        "#...................#",
        "#..###...###...###..#",
        "#...................#",
        "#####################",
    ];

    private static readonly Direction[] TraversalDirections =
    [
        Direction.Up,
        Direction.Left,
        Direction.Right,
        Direction.Down,
    ];

    private readonly TileType[,] _tiles;

    private Maze(
        TileType[,] tiles,
        IReadOnlyList<GridPosition> playerStartPositions,
        IReadOnlyList<GridPosition> ghostStartPositions,
        IReadOnlyList<GridPosition> pelletPositions)
    {
        _tiles = tiles;
        Width = tiles.GetLength(0);
        Height = tiles.GetLength(1);
        PlayerStartPositions = playerStartPositions;
        GhostStartPositions = ghostStartPositions;
        PelletPositions = pelletPositions;
    }

    public int Width { get; }

    public int Height { get; }

    public IReadOnlyList<GridPosition> PlayerStartPositions { get; }

    public IReadOnlyList<GridPosition> GhostStartPositions { get; }

    public IReadOnlyList<GridPosition> PelletPositions { get; }

    public static Maze CreateDefault() => Parse(DefaultLayout);

    public static Maze Parse(IEnumerable<string> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);

        string[] layout = rows.ToArray();

        if (layout.Length < 3)
        {
            throw new MazeValidationException("Maze must contain at least three rows.");
        }

        int width = layout[0].Length;

        if (width < 3)
        {
            throw new MazeValidationException("Maze rows must contain at least three columns.");
        }

        if (layout.Any(row => row.Length != width))
        {
            throw new MazeValidationException("All maze rows must have the same width.");
        }

        var tiles = new TileType[width, layout.Length];
        var pellets = new List<GridPosition>();
        var ghosts = new List<GridPosition>();
        GridPosition? playerOneStart = null;
        GridPosition? playerTwoStart = null;

        for (int y = 0; y < layout.Length; y++)
        {
            for (int x = 0; x < width; x++)
            {
                char symbol = layout[y][x];
                var position = new GridPosition(x, y);
                bool isBoundary = x == 0 || y == 0 || x == width - 1 || y == layout.Length - 1;

                if (isBoundary && symbol != WallSymbol)
                {
                    throw new MazeValidationException("The outer maze boundary must consist of walls.");
                }

                switch (symbol)
                {
                    case WallSymbol:
                        tiles[x, y] = TileType.Wall;
                        break;
                    case PelletSymbol:
                        tiles[x, y] = TileType.Floor;
                        pellets.Add(position);
                        break;
                    case EmptyFloorSymbol:
                        tiles[x, y] = TileType.Floor;
                        break;
                    case PlayerOneSymbol:
                        if (playerOneStart is not null)
                        {
                            throw new MazeValidationException("Maze must contain exactly one player '1' start.");
                        }

                        tiles[x, y] = TileType.Floor;
                        playerOneStart = position;
                        break;
                    case PlayerTwoSymbol:
                        if (playerTwoStart is not null)
                        {
                            throw new MazeValidationException("Maze must contain exactly one player '2' start.");
                        }

                        tiles[x, y] = TileType.Floor;
                        playerTwoStart = position;
                        break;
                    case GhostSymbol:
                        tiles[x, y] = TileType.Floor;
                        ghosts.Add(position);
                        break;
                    default:
                        throw new MazeValidationException(
                            $"Unsupported maze symbol '{symbol}' at ({x}, {y}).");
                }
            }
        }

        if (playerOneStart is null || playerTwoStart is null)
        {
            throw new MazeValidationException("Maze must contain player starts '1' and '2'.");
        }

        if (ghosts.Count == 0)
        {
            throw new MazeValidationException("Maze must contain at least one ghost start 'G'.");
        }

        ValidateReachability(tiles, playerOneStart.Value);

        return new Maze(
            tiles,
            new ReadOnlyCollection<GridPosition>([playerOneStart.Value, playerTwoStart.Value]),
            ghosts.AsReadOnly(),
            pellets.AsReadOnly());
    }

    public bool IsInside(GridPosition position)
    {
        return position.X >= 0
            && position.Y >= 0
            && position.X < Width
            && position.Y < Height;
    }

    public bool IsWalkable(GridPosition position)
    {
        return IsInside(position) && _tiles[position.X, position.Y] == TileType.Floor;
    }

    public TileType GetTile(GridPosition position)
    {
        if (!IsInside(position))
        {
            throw new ArgumentOutOfRangeException(nameof(position));
        }

        return _tiles[position.X, position.Y];
    }

    private static void ValidateReachability(TileType[,] tiles, GridPosition start)
    {
        int width = tiles.GetLength(0);
        int height = tiles.GetLength(1);
        var visited = new HashSet<GridPosition> { start };
        var queue = new Queue<GridPosition>();
        queue.Enqueue(start);

        while (queue.TryDequeue(out GridPosition current))
        {
            foreach (Direction direction in TraversalDirections)
            {
                GridPosition next = current.Move(direction);

                if (next.X < 0
                    || next.Y < 0
                    || next.X >= width
                    || next.Y >= height
                    || tiles[next.X, next.Y] == TileType.Wall
                    || !visited.Add(next))
                {
                    continue;
                }

                queue.Enqueue(next);
            }
        }

        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                if (tiles[x, y] == TileType.Floor && !visited.Contains(new GridPosition(x, y)))
                {
                    throw new MazeValidationException(
                        $"Walkable tile ({x}, {y}) is unreachable from the player start.");
                }
            }
        }
    }
}
