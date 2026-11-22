using System.Collections.ObjectModel;
using Pacman.GameLogic;

namespace Pacman.Server;

public sealed class MatchManager
{
    public const int DefaultMaximumRooms = 100;

    private readonly object _sync = new();
    private readonly int _maximumRooms;
    private readonly Func<Maze> _mazeFactory;
    private readonly GameEngineOptions _engineOptions;
    private readonly Dictionary<Guid, MatchRoom> _rooms = [];
    private readonly Dictionary<Guid, Guid> _participantRooms = [];

    public MatchManager(
        int maximumRooms = DefaultMaximumRooms,
        Func<Maze>? mazeFactory = null,
        GameEngineOptions? engineOptions = null)
    {
        if (maximumRooms <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maximumRooms));
        }

        _maximumRooms = maximumRooms;
        _mazeFactory = mazeFactory ?? Maze.CreateDefault;
        _engineOptions = engineOptions ?? new GameEngineOptions();
    }

    public int RoomCount
    {
        get
        {
            lock (_sync)
            {
                return _rooms.Count;
            }
        }
    }

    public bool TryCreateRoom(out Guid roomId)
    {
        lock (_sync)
        {
            if (_rooms.Count >= _maximumRooms)
            {
                roomId = Guid.Empty;
                return false;
            }

            do
            {
                roomId = Guid.NewGuid();
            }
            while (_rooms.ContainsKey(roomId));

            _rooms.Add(
                roomId,
                new MatchRoom(roomId, _mazeFactory(), _engineOptions));
            return true;
        }
    }

    public RoomJoinResult TryCreateRoomAndJoin(Guid participantId, out Guid roomId)
    {
        lock (_sync)
        {
            if (_participantRooms.ContainsKey(participantId))
            {
                roomId = Guid.Empty;
                return RoomJoinResult.AlreadyInAnotherRoom;
            }

            if (_rooms.Count >= _maximumRooms)
            {
                roomId = Guid.Empty;
                return RoomJoinResult.RoomLimitReached;
            }

            do
            {
                roomId = Guid.NewGuid();
            }
            while (_rooms.ContainsKey(roomId));

            var room = new MatchRoom(roomId, _mazeFactory(), _engineOptions);
            RoomJoinResult result = room.TryAddParticipant(participantId);

            if (result != RoomJoinResult.Joined)
            {
                roomId = Guid.Empty;
                return result;
            }

            _rooms.Add(roomId, room);
            _participantRooms.Add(participantId, roomId);
            return RoomJoinResult.Joined;
        }
    }

    public bool TryGetParticipantRoom(Guid participantId, out Guid roomId)
    {
        lock (_sync)
        {
            return _participantRooms.TryGetValue(participantId, out roomId);
        }
    }

    public MatchRoomSnapshot? GetRoomSnapshot(Guid roomId)
    {
        MatchRoom? room;

        lock (_sync)
        {
            _rooms.TryGetValue(roomId, out room);
        }

        return room?.GetSnapshot();
    }

    public ReadOnlyCollection<MatchRoomSummary> GetRooms()
    {
        MatchRoom[] rooms;

        lock (_sync)
        {
            rooms = _rooms.Values.ToArray();
        }

        return Array.AsReadOnly(rooms
            .Select(room => room.GetSummary())
            .OrderBy(room => room.RoomId)
            .ToArray());
    }

    public RoomJoinResult JoinRoom(Guid roomId, Guid participantId)
    {
        lock (_sync)
        {
            if (!_rooms.TryGetValue(roomId, out MatchRoom? room))
            {
                return RoomJoinResult.RoomNotFound;
            }

            if (_participantRooms.TryGetValue(participantId, out Guid existingRoomId))
            {
                return existingRoomId == roomId
                    ? RoomJoinResult.AlreadyJoined
                    : RoomJoinResult.AlreadyInAnotherRoom;
            }

            RoomJoinResult result = room.TryAddParticipant(participantId);

            if (result == RoomJoinResult.Joined)
            {
                _participantRooms.Add(participantId, roomId);
            }

            return result;
        }
    }

    public bool LeaveRoom(Guid participantId)
    {
        lock (_sync)
        {
            if (!_participantRooms.TryGetValue(participantId, out Guid roomId)
                || !_rooms.TryGetValue(roomId, out MatchRoom? room)
                || !room.RemoveParticipant(participantId))
            {
                return false;
            }

            _participantRooms.Remove(participantId);
            return true;
        }
    }

    public bool EnqueueCommand(Guid roomId, RoomInputCommand command)
    {
        lock (_sync)
        {
            return _participantRooms.TryGetValue(command.ParticipantId, out Guid participantRoomId)
                && participantRoomId == roomId
                && _rooms.TryGetValue(roomId, out MatchRoom? room)
                && room.EnqueueCommand(command);
        }
    }

    public bool TickRoom(Guid roomId)
    {
        MatchRoom? room;

        lock (_sync)
        {
            _rooms.TryGetValue(roomId, out room);
        }

        if (room is null)
        {
            return false;
        }

        room.Tick();
        return true;
    }

    public void TickAll()
    {
        MatchRoom[] rooms;

        lock (_sync)
        {
            rooms = _rooms.Values.ToArray();
        }

        foreach (MatchRoom room in rooms.OrderBy(room => room.RoomId))
        {
            room.Tick();
        }
    }

    public bool TryRemoveEmptyRoom(Guid roomId)
    {
        lock (_sync)
        {
            return _rooms.TryGetValue(roomId, out MatchRoom? room)
                && room.IsEmpty
                && _rooms.Remove(roomId);
        }
    }

    public bool TryRemoveFinishedRoom(Guid roomId)
    {
        lock (_sync)
        {
            if (!_rooms.TryGetValue(roomId, out MatchRoom? room)
                || room.Status != MatchRoomStatus.Finished)
            {
                return false;
            }

            MatchRoomSnapshot snapshot = room.GetSnapshot();

            foreach (ParticipantSnapshot participant in snapshot.Participants)
            {
                _participantRooms.Remove(participant.ParticipantId);
            }

            return _rooms.Remove(roomId);
        }
    }
}
