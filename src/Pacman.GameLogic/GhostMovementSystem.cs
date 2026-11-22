namespace Pacman.GameLogic;

internal static class GhostMovementSystem
{
    private static readonly Direction[][] DirectionPriorities =
    [
        [Direction.Up, Direction.Left, Direction.Down, Direction.Right],
        [Direction.Left, Direction.Down, Direction.Right, Direction.Up],
        [Direction.Down, Direction.Right, Direction.Up, Direction.Left],
        [Direction.Right, Direction.Up, Direction.Left, Direction.Down],
    ];

    public static void MoveGhosts(Maze maze, IReadOnlyList<GhostState> ghosts)
    {
        foreach (GhostState ghost in ghosts.OrderBy(ghost => ghost.Id))
        {
            MoveGhost(maze, ghost);
        }
    }

    private static void MoveGhost(Maze maze, GhostState ghost)
    {
        if (ghost.Direction != Direction.None)
        {
            GridPosition forward = ghost.Position.Move(ghost.Direction);

            if (maze.IsWalkable(forward))
            {
                ghost.Position = forward;
                return;
            }
        }

        Direction[] priorities = DirectionPriorities[(ghost.Id - 1) % DirectionPriorities.Length];

        foreach (Direction direction in priorities)
        {
            GridPosition target = ghost.Position.Move(direction);

            if (!maze.IsWalkable(target))
            {
                continue;
            }

            ghost.Direction = direction;
            ghost.Position = target;
            return;
        }

        ghost.Direction = Direction.None;
    }
}
