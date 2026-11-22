using Pacman.GameLogic;

namespace Pacman.Tests;

public sealed class MazeTests
{
    [Fact]
    public void CreateDefault_LoadsConnectedSymmetricTwentyOneByTwentyOneMap()
    {
        Maze maze = Maze.CreateDefault();

        Assert.Equal(21, maze.Width);
        Assert.Equal(21, maze.Height);
        Assert.Equal(2, maze.PlayerStartPositions.Count);
        Assert.Equal(3, maze.GhostStartPositions.Count);
        Assert.NotEmpty(maze.PelletPositions);

        foreach (GridPosition start in maze.PlayerStartPositions.Concat(maze.GhostStartPositions))
        {
            Assert.True(maze.IsWalkable(start));
        }

        for (int y = 0; y < maze.Height; y++)
        {
            for (int x = 0; x < maze.Width; x++)
            {
                Assert.Equal(
                    maze.GetTile(new GridPosition(x, y)),
                    maze.GetTile(new GridPosition(maze.Width - 1 - x, y)));
            }
        }
    }

    [Fact]
    public void Parse_RejectsRowsWithDifferentWidths()
    {
        string[] layout =
        [
            "#######",
            "#1.G2#",
            "#######",
        ];

        Assert.Throws<MazeValidationException>(() => Maze.Parse(layout));
    }

    [Fact]
    public void Parse_RejectsUnreachableWalkableTilesAndPellets()
    {
        string[] layout =
        [
            "#######",
            "#1#.#2#",
            "#-###-#",
            "#--G--#",
            "#######",
        ];

        Assert.Throws<MazeValidationException>(() => Maze.Parse(layout));
    }
}
