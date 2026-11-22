namespace Pacman.GameLogic;

public sealed class GameEngine
{
    private static readonly Direction[] RespawnSearchDirections =
    [
        Direction.Up,
        Direction.Left,
        Direction.Right,
        Direction.Down,
    ];

    private readonly GameEngineOptions _options;
    private readonly PlayerState[] _players;
    private TimeSpan _playerMovementAccumulator;
    private TimeSpan _ghostMovementAccumulator;

    public GameEngine(
        Maze maze,
        Guid playerOneId,
        Guid playerTwoId,
        GameEngineOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(maze);

        if (playerOneId == playerTwoId)
        {
            throw new ArgumentException("Player identifiers must be different.");
        }

        _options = options ?? new GameEngineOptions();
        _options.Validate();

        _players =
        [
            new PlayerState(playerOneId, maze.PlayerStartPositions[0], _options.InitialLives),
            new PlayerState(playerTwoId, maze.PlayerStartPositions[1], _options.InitialLives),
        ];

        Array.Sort(_players, (left, right) => left.Id.CompareTo(right.Id));

        GhostState[] ghosts = maze.GhostStartPositions
            .Select((position, index) => new GhostState(index + 1, position))
            .ToArray();

        Dictionary<GridPosition, Pellet> pellets = maze.PelletPositions
            .ToDictionary(position => position, position => new Pellet(position));

        State = new GameState(maze, _players, ghosts, pellets);
    }

    public static TimeSpan TickDuration { get; } = TimeSpan.FromMilliseconds(50);

    public GameState State { get; }

    public bool Start()
    {
        if (State.Status != GameStatus.Waiting)
        {
            return false;
        }

        State.Status = GameStatus.Running;

        if (State.RemainingPelletCount == 0)
        {
            FinishMatch(GameEndReason.AllPelletsCollected);
        }

        return true;
    }

    public bool ApplyCommand(PlayerCommand command)
    {
        if (State.Status == GameStatus.Finished || !IsValidDirection(command.Direction))
        {
            return false;
        }

        PlayerState? player = _players.FirstOrDefault(candidate => candidate.Id == command.PlayerId);

        if (player is null || player.IsEliminated)
        {
            return false;
        }

        player.Direction = command.Direction;
        return true;
    }

    public void Tick()
    {
        if (State.Status != GameStatus.Running)
        {
            return;
        }

        State.ElapsedTime += TickDuration;
        UpdateRespawnProtection();
        bool playerStep = AdvanceAccumulator(
            ref _playerMovementAccumulator,
            _options.MovementStepInterval);
        bool ghostStep = AdvanceAccumulator(
            ref _ghostMovementAccumulator,
            _options.GhostMovementStepInterval);

        GridPosition[] previousPlayerPositions = _players
            .Select(player => player.Position)
            .ToArray();
        GridPosition[] previousGhostPositions = State.Ghosts
            .Select(ghost => ghost.Position)
            .ToArray();

        if (playerStep)
        {
            MovePlayersSimultaneously();
        }

        if (ghostStep)
        {
            GhostMovementSystem.MoveGhosts(State.Maze, State.Ghosts);
        }

        HandleGhostCollisions(previousPlayerPositions, previousGhostPositions);

        if (playerStep && State.Status == GameStatus.Running)
        {
            CollectPellets();
        }

        if (State.Status == GameStatus.Running && State.ElapsedTime >= _options.MatchDuration)
        {
            FinishMatch(GameEndReason.TimeExpired);
        }
    }

    public bool FinishByDisconnect(Guid disconnectedPlayerId)
    {
        if (State.Status != GameStatus.Running
            || !State.Players.ContainsKey(disconnectedPlayerId))
        {
            return false;
        }

        Guid winnerPlayerId = _players
            .Single(player => player.Id != disconnectedPlayerId)
            .Id;

        FinishMatch(
            GameEndReason.Disconnect,
            winnerPlayerId,
            disconnectedPlayerId);
        return true;
    }

    private static bool IsValidDirection(Direction direction)
    {
        return direction is Direction.None
            or Direction.Up
            or Direction.Down
            or Direction.Left
            or Direction.Right;
    }

    private static bool AdvanceAccumulator(ref TimeSpan accumulator, TimeSpan interval)
    {
        accumulator += TickDuration;

        if (accumulator < interval)
        {
            return false;
        }

        accumulator -= interval;
        return true;
    }

    private void UpdateRespawnProtection()
    {
        foreach (PlayerState player in _players)
        {
            if (player.RespawnProtectionRemaining <= TimeSpan.Zero)
            {
                continue;
            }

            TimeSpan remaining = player.RespawnProtectionRemaining - TickDuration;
            player.RespawnProtectionRemaining = remaining > TimeSpan.Zero
                ? remaining
                : TimeSpan.Zero;
        }
    }

    private void MovePlayersSimultaneously()
    {
        PlayerState first = _players[0];
        PlayerState second = _players[1];
        GridPosition firstTarget = GetProposedPosition(first);
        GridPosition secondTarget = GetProposedPosition(second);

        if (first.IsEliminated)
        {
            second.Position = secondTarget;
            return;
        }

        if (second.IsEliminated)
        {
            first.Position = firstTarget;
            return;
        }

        bool sameDestination = firstTarget == secondTarget;
        bool swappingPositions = firstTarget == second.Position
            && secondTarget == first.Position;

        if (sameDestination || swappingPositions)
        {
            return;
        }

        first.Position = firstTarget;
        second.Position = secondTarget;
    }

    private GridPosition GetProposedPosition(PlayerState player)
    {
        if (player.IsEliminated || player.Direction == Direction.None)
        {
            return player.Position;
        }

        GridPosition target = player.Position.Move(player.Direction);
        return State.Maze.IsWalkable(target) ? target : player.Position;
    }

    private void HandleGhostCollisions(
        IReadOnlyList<GridPosition> previousPlayerPositions,
        IReadOnlyList<GridPosition> previousGhostPositions)
    {
        HashSet<GridPosition> ghostPositions = State.Ghosts
            .Select(ghost => ghost.Position)
            .ToHashSet();

        for (int playerIndex = 0; playerIndex < _players.Length; playerIndex++)
        {
            PlayerState player = _players[playerIndex];

            if (player.IsEliminated
                || player.RespawnProtectionRemaining > TimeSpan.Zero)
            {
                continue;
            }

            bool collided = ghostPositions.Contains(player.Position);

            for (int ghostIndex = 0;
                !collided && ghostIndex < State.Ghosts.Count;
                ghostIndex++)
            {
                GhostState ghost = State.Ghosts[ghostIndex];
                bool playerMoved = previousPlayerPositions[playerIndex] != player.Position;
                bool ghostMoved = previousGhostPositions[ghostIndex] != ghost.Position;

                bool startedTogether = previousPlayerPositions[playerIndex]
                    == previousGhostPositions[ghostIndex];
                bool swappedPositions = playerMoved
                    && ghostMoved
                    && previousPlayerPositions[playerIndex] == ghost.Position
                    && player.Position == previousGhostPositions[ghostIndex];

                collided = startedTogether || swappedPositions;
            }

            if (!collided)
            {
                continue;
            }

            player.Lives--;
            player.Direction = Direction.None;

            if (player.Lives > 0)
            {
                player.Position = FindSafeRespawnPosition(player, ghostPositions);
                player.RespawnProtectionRemaining = _options.RespawnProtectionDuration;
            }
            else
            {
                player.RespawnProtectionRemaining = TimeSpan.Zero;
            }
        }

        if (_players.All(player => player.IsEliminated))
        {
            FinishMatch(GameEndReason.AllPlayersEliminated);
        }
    }

    private GridPosition FindSafeRespawnPosition(
        PlayerState player,
        IReadOnlySet<GridPosition> ghostPositions)
    {
        var occupiedByOtherPlayers = _players
            .Where(other => other.Id != player.Id && !other.IsEliminated)
            .Select(other => other.Position)
            .ToHashSet();

        var visited = new HashSet<GridPosition> { player.StartPosition };
        var queue = new Queue<GridPosition>();
        queue.Enqueue(player.StartPosition);

        while (queue.TryDequeue(out GridPosition candidate))
        {
            if (State.Maze.IsWalkable(candidate)
                && !ghostPositions.Contains(candidate)
                && !occupiedByOtherPlayers.Contains(candidate))
            {
                return candidate;
            }

            foreach (Direction direction in RespawnSearchDirections)
            {
                GridPosition next = candidate.Move(direction);

                if (State.Maze.IsWalkable(next) && visited.Add(next))
                {
                    queue.Enqueue(next);
                }
            }
        }

        throw new InvalidOperationException($"No safe respawn tile exists for player {player.Id}.");
    }

    private void CollectPellets()
    {
        foreach (PlayerState player in _players)
        {
            if (player.IsEliminated
                || !State.Pellets.TryGetValue(player.Position, out Pellet? pellet)
                || pellet.IsCollected)
            {
                continue;
            }

            pellet.IsCollected = true;
            player.Score = checked(player.Score + _options.PelletPoints);
        }

        if (State.RemainingPelletCount == 0)
        {
            FinishMatch(GameEndReason.AllPelletsCollected);
        }
    }

    private void FinishMatch(
        GameEndReason reason,
        Guid? forcedWinnerId = null,
        Guid? disconnectedPlayerId = null)
    {
        if (State.Status == GameStatus.Finished)
        {
            return;
        }

        State.Status = GameStatus.Finished;
        PlayerState first = _players[0];
        PlayerState second = _players[1];
        Guid? winnerId = forcedWinnerId ?? (first.Score == second.Score
            ? null
            : first.Score > second.Score
                ? first.Id
                : second.Id);

        State.Result = new GameResult(winnerId, reason, disconnectedPlayerId);
    }
}
