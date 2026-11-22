using Pacman.GameLogic;

namespace Pacman.Server;

public sealed class MatchRoom
{
    public const int MaximumParticipants = 2;

    private readonly object _sync = new();
    private readonly Maze _maze;
    private readonly GameEngineOptions _engineOptions;
    private readonly List<Guid> _participants = [];
    private readonly Dictionary<Guid, Direction> _pendingDirections = [];

    private GameEngine? _engine;
    private MatchRoomStatus _status = MatchRoomStatus.Waiting;

    public MatchRoom(
        Guid roomId,
        Maze? maze = null,
        GameEngineOptions? engineOptions = null)
    {
        if (roomId == Guid.Empty)
        {
            throw new ArgumentException("Room identifier cannot be empty.", nameof(roomId));
        }

        RoomId = roomId;
        _maze = maze ?? Maze.CreateDefault();
        _engineOptions = engineOptions ?? new GameEngineOptions();
    }

    public Guid RoomId { get; }

    public MatchRoomStatus Status
    {
        get
        {
            lock (_sync)
            {
                return _status;
            }
        }
    }

    public int ParticipantCount
    {
        get
        {
            lock (_sync)
            {
                return _participants.Count;
            }
        }
    }

    public bool IsEmpty
    {
        get
        {
            lock (_sync)
            {
                return _participants.Count == 0;
            }
        }
    }

    public RoomJoinResult TryAddParticipant(Guid participantId)
    {
        if (participantId == Guid.Empty)
        {
            throw new ArgumentException(
                "Participant identifier cannot be empty.",
                nameof(participantId));
        }

        lock (_sync)
        {
            if (_status == MatchRoomStatus.Finished)
            {
                return RoomJoinResult.RoomFinished;
            }

            if (_participants.Contains(participantId))
            {
                return RoomJoinResult.AlreadyJoined;
            }

            if (_participants.Count >= MaximumParticipants)
            {
                return RoomJoinResult.RoomFull;
            }

            _participants.Add(participantId);

            if (_participants.Count == MaximumParticipants)
            {
                _engine = new GameEngine(
                    _maze,
                    _participants[0],
                    _participants[1],
                    _engineOptions);
                _engine.Start();
                _status = _engine.State.Status == GameStatus.Finished
                    ? MatchRoomStatus.Finished
                    : MatchRoomStatus.Running;
            }

            return RoomJoinResult.Joined;
        }
    }

    public bool RemoveParticipant(Guid participantId)
    {
        lock (_sync)
        {
            int participantIndex = _participants.IndexOf(participantId);

            if (participantIndex < 0)
            {
                return false;
            }

            if (_status == MatchRoomStatus.Running)
            {
                _engine!.FinishByDisconnect(participantId);
                _status = MatchRoomStatus.Finished;
                _pendingDirections.Clear();
            }

            _participants.RemoveAt(participantIndex);
            _pendingDirections.Remove(participantId);
            return true;
        }
    }

    public bool ContainsParticipant(Guid participantId)
    {
        lock (_sync)
        {
            return _participants.Contains(participantId);
        }
    }

    public bool EnqueueCommand(RoomInputCommand command)
    {
        lock (_sync)
        {
            if (_status != MatchRoomStatus.Running
                || !_participants.Contains(command.ParticipantId)
                || !IsValidDirection(command.Direction))
            {
                return false;
            }

            // Direction is desired state, so a newer command replaces the pending one.
            _pendingDirections[command.ParticipantId] = command.Direction;
            return true;
        }
    }

    public void Tick()
    {
        lock (_sync)
        {
            if (_status != MatchRoomStatus.Running)
            {
                return;
            }

            foreach ((Guid participantId, Direction direction) in _pendingDirections
                .OrderBy(entry => entry.Key)
                .Select(entry => (entry.Key, entry.Value)))
            {
                _engine!.ApplyCommand(new PlayerCommand(participantId, direction));
            }

            _pendingDirections.Clear();
            _engine!.Tick();

            if (_engine.State.Status == GameStatus.Finished)
            {
                _status = MatchRoomStatus.Finished;
            }
        }
    }

    public MatchRoomSnapshot GetSnapshot()
    {
        lock (_sync)
        {
            return new MatchRoomSnapshot(
                RoomId,
                _status,
                _participants,
                _engine?.State,
                _engineOptions.MatchDuration);
        }
    }

    public MatchRoomSummary GetSummary()
    {
        lock (_sync)
        {
            return new MatchRoomSummary(RoomId, _status, _participants.Count);
        }
    }

    private static bool IsValidDirection(Direction direction)
    {
        return direction is Direction.None
            or Direction.Up
            or Direction.Down
            or Direction.Left
            or Direction.Right;
    }
}
