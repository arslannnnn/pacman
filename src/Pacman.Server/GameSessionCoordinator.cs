using System.Collections.Concurrent;
using System.Net.Sockets;
using Pacman.GameLogic;
using Pacman.Shared;

namespace Pacman.Server;

public sealed class GameSessionCoordinator
{
    private static readonly TimeSpan DefaultSendTimeout = TimeSpan.FromMilliseconds(500);

    private readonly ConcurrentDictionary<Guid, ClientSession> _connections = new();
    private readonly TimeSpan _sendTimeout;
    private readonly Action<string>? _log;

    public GameSessionCoordinator(
        MatchManager? matchManager = null,
        TimeSpan? sendTimeout = null,
        Action<string>? log = null)
    {
        MatchManager = matchManager ?? new MatchManager();
        _sendTimeout = sendTimeout ?? DefaultSendTimeout;
        _log = log;
    }

    public MatchManager MatchManager { get; }

    public Guid RegisterConnection(
        Guid connectionId,
        SocketMessageTransport transport,
        Action closeConnection)
    {
        var session = new ClientSession(
            connectionId,
            Guid.NewGuid(),
            transport,
            closeConnection);

        if (!_connections.TryAdd(connectionId, session))
        {
            throw new InvalidOperationException($"Connection {connectionId} is already registered.");
        }

        return session.ParticipantId;
    }

    public void Disconnect(Guid connectionId)
    {
        if (!_connections.TryRemove(connectionId, out ClientSession? session))
        {
            return;
        }

        Guid? roomId = session.GetRoomId();

        if (roomId is not null)
        {
            MatchManager.LeaveRoom(session.ParticipantId);
            MatchRoomSnapshot? snapshot = MatchManager.GetRoomSnapshot(roomId.Value);

            if (snapshot is not null
                && snapshot.Status == MatchRoomStatus.Waiting
                && snapshot.Participants.Count == 0)
            {
                MatchManager.TryRemoveEmptyRoom(roomId.Value);
            }
            else if (snapshot?.Status == MatchRoomStatus.Finished
                && !_connections.Values.Any(
                    connection => connection.GetRoomId() == roomId.Value))
            {
                // If every participant disconnected before the publication loop could
                // deliver game_over, no recipient remains and the result can be released.
                MatchManager.TryRemoveFinishedRoom(roomId.Value);
            }
        }

        session.ClearRoom();
    }

    public async Task HandleMessageAsync(
        Guid connectionId,
        ProtocolMessage message,
        CancellationToken cancellationToken)
    {
        if (!_connections.TryGetValue(connectionId, out ClientSession? session))
        {
            return;
        }

        switch (message)
        {
            case CreateRoomMessage:
                await HandleCreateRoomAsync(session, cancellationToken);
                break;
            case ListRoomsMessage:
                await HandleListRoomsAsync(session, cancellationToken);
                break;
            case JoinRoomMessage joinRoom:
                await HandleJoinRoomAsync(session, joinRoom.RoomId, cancellationToken);
                break;
            case LeaveRoomMessage:
                await HandleLeaveRoomAsync(session, cancellationToken);
                break;
            case PlayerInputMessage input:
                await HandlePlayerInputAsync(session, input.Direction, cancellationToken);
                break;
            default:
                await SendErrorAsync(
                    session,
                    ProtocolErrorCodes.UnexpectedMessage,
                    $"Message type '{message.Type}' is not valid from a connected client.",
                    cancellationToken);
                break;
        }
    }

    public void TickAll() => MatchManager.TickAll();

    public async Task PublishSnapshotsAsync(CancellationToken cancellationToken)
    {
        ClientSession[] sessions = _connections.Values.ToArray();
        var publications = new List<Publication>(sessions.Length);
        var finishedRooms = new HashSet<Guid>();

        foreach (IGrouping<Guid, ClientSession> roomSessions in sessions
            .Select(session => (Session: session, RoomId: session.GetRoomId()))
            .Where(item => item.RoomId is not null && item.Session.IsPublicationReady())
            .GroupBy(item => item.RoomId!.Value, item => item.Session))
        {
            MatchRoomSnapshot? snapshot = MatchManager.GetRoomSnapshot(roomSessions.Key);

            if (snapshot is null)
            {
                continue;
            }

            ProtocolMessage publicationMessage = snapshot.Status switch
            {
                MatchRoomStatus.Running => new GameStateMessage(CreateGameStateDto(snapshot)),
                MatchRoomStatus.Finished => new GameOverMessage(CreateGameStateDto(snapshot)),
                _ => new RoomStateMessage(CreateRoomStateDto(snapshot)),
            };

            bool isGameOver = snapshot.Status == MatchRoomStatus.Finished;

            if (isGameOver)
            {
                finishedRooms.Add(snapshot.RoomId);
            }

            foreach (ClientSession session in roomSessions)
            {
                if (isGameOver && session.HasGameOverBeenSent(snapshot.RoomId))
                {
                    continue;
                }

                publications.Add(new Publication(
                    session,
                    snapshot.RoomId,
                    isGameOver,
                    SendWithTimeoutAsync(session, publicationMessage, cancellationToken)));
            }
        }

        if (publications.Count > 0)
        {
            bool[] results = await Task.WhenAll(publications.Select(item => item.SendTask));

            for (int index = 0; index < publications.Count; index++)
            {
                Publication publication = publications[index];

                if (results[index] && publication.IsGameOver)
                {
                    publication.Session.MarkGameOverSent(publication.RoomId);
                }
            }
        }

        foreach (Guid roomId in finishedRooms)
        {
            ClientSession[] remainingSessions = _connections.Values
                .Where(session => session.GetRoomId() == roomId)
                .ToArray();

            if (remainingSessions.All(session => session.HasGameOverBeenSent(roomId))
                && MatchManager.TryRemoveFinishedRoom(roomId))
            {
                foreach (ClientSession session in remainingSessions)
                {
                    session.ClearRoom(roomId);
                }
            }
        }
    }

    private async Task HandleCreateRoomAsync(
        ClientSession session,
        CancellationToken cancellationToken)
    {
        RoomJoinResult result = MatchManager.TryCreateRoomAndJoin(
            session.ParticipantId,
            out Guid roomId);

        if (result != RoomJoinResult.Joined)
        {
            await SendJoinErrorAsync(session, result, cancellationToken);
            return;
        }

        session.SetRoomId(roomId);
        MatchRoomSnapshot snapshot = MatchManager.GetRoomSnapshot(roomId)!;
        ParticipantSnapshot participant = snapshot.Participants.Single(
            item => item.ParticipantId == session.ParticipantId);

        await SendWithTimeoutAsync(session, new RoomCreatedMessage(roomId), cancellationToken);
        await SendWithTimeoutAsync(
            session,
            new RoomJoinedMessage(roomId, participant.PlayerId, participant.Slot),
            cancellationToken);
        await SendWithTimeoutAsync(
            session,
            new RoomStateMessage(CreateRoomStateDto(snapshot)),
            cancellationToken);
        session.EnablePublications();
    }

    private async Task HandleListRoomsAsync(
        ClientSession session,
        CancellationToken cancellationToken)
    {
        RoomInfoDto[] rooms = MatchManager.GetRooms()
            .Select(room => new RoomInfoDto(
                room.RoomId,
                ToProtocolName(room.Status),
                room.ParticipantCount,
                MatchRoom.MaximumParticipants))
            .ToArray();

        await SendWithTimeoutAsync(session, new RoomListMessage(rooms), cancellationToken);
    }

    private async Task HandleJoinRoomAsync(
        ClientSession session,
        Guid roomId,
        CancellationToken cancellationToken)
    {
        RoomJoinResult result = MatchManager.JoinRoom(roomId, session.ParticipantId);

        if (result != RoomJoinResult.Joined)
        {
            await SendJoinErrorAsync(session, result, cancellationToken);
            return;
        }

        session.SetRoomId(roomId);
        MatchRoomSnapshot snapshot = MatchManager.GetRoomSnapshot(roomId)!;
        ParticipantSnapshot participant = snapshot.Participants.Single(
            item => item.ParticipantId == session.ParticipantId);

        await SendWithTimeoutAsync(
            session,
            new RoomJoinedMessage(roomId, participant.PlayerId, participant.Slot),
            cancellationToken);
        session.EnablePublications();
    }

    private async Task HandleLeaveRoomAsync(
        ClientSession session,
        CancellationToken cancellationToken)
    {
        Guid? roomId = session.GetRoomId();

        if (roomId is null || !MatchManager.LeaveRoom(session.ParticipantId))
        {
            await SendErrorAsync(
                session,
                ProtocolErrorCodes.NotInRoom,
                "The connection is not participating in a room.",
                cancellationToken);
            return;
        }

        session.ClearRoom(roomId.Value);
        await SendWithTimeoutAsync(session, new RoomLeftMessage(roomId.Value), cancellationToken);
        MatchRoomSnapshot? snapshot = MatchManager.GetRoomSnapshot(roomId.Value);

        if (snapshot is not null
            && snapshot.Status == MatchRoomStatus.Waiting
            && snapshot.Participants.Count == 0)
        {
            MatchManager.TryRemoveEmptyRoom(roomId.Value);
        }
    }

    private async Task HandlePlayerInputAsync(
        ClientSession session,
        string directionText,
        CancellationToken cancellationToken)
    {
        if (!TryParseDirection(directionText, out Direction direction))
        {
            await SendErrorAsync(
                session,
                ProtocolErrorCodes.InvalidDirection,
                "Direction must be one of: none, up, down, left, right.",
                cancellationToken);
            return;
        }

        Guid? roomId = session.GetRoomId();

        if (roomId is null
            || !MatchManager.EnqueueCommand(
                roomId.Value,
                new RoomInputCommand(session.ParticipantId, direction)))
        {
            await SendErrorAsync(
                session,
                ProtocolErrorCodes.InputRejected,
                "Player input is only accepted while participating in a running match.",
                cancellationToken);
        }
    }

    private async Task SendJoinErrorAsync(
        ClientSession session,
        RoomJoinResult result,
        CancellationToken cancellationToken)
    {
        (string code, string message) = result switch
        {
            RoomJoinResult.RoomNotFound =>
                (ProtocolErrorCodes.RoomNotFound, "The requested room does not exist."),
            RoomJoinResult.AlreadyJoined =>
                (ProtocolErrorCodes.AlreadyJoined, "The participant is already in this room."),
            RoomJoinResult.AlreadyInAnotherRoom =>
                (ProtocolErrorCodes.AlreadyInRoom, "The participant is already in another room."),
            RoomJoinResult.RoomFull =>
                (ProtocolErrorCodes.RoomFull, "The requested room already has two participants."),
            RoomJoinResult.RoomFinished =>
                (ProtocolErrorCodes.RoomFinished, "The requested room has already finished."),
            RoomJoinResult.RoomLimitReached =>
                (ProtocolErrorCodes.RoomLimitReached, "The server room limit has been reached."),
            _ => (ProtocolErrorCodes.JoinFailed, "The room operation failed."),
        };

        await SendErrorAsync(session, code, message, cancellationToken);
    }

    private async Task SendErrorAsync(
        ClientSession session,
        string code,
        string message,
        CancellationToken cancellationToken)
    {
        await SendWithTimeoutAsync(
            session,
            new ErrorMessage(code, message),
            cancellationToken);
    }

    private async Task<bool> SendWithTimeoutAsync(
        ClientSession session,
        ProtocolMessage message,
        CancellationToken cancellationToken)
    {
        using var sendCancellation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        sendCancellation.CancelAfter(_sendTimeout);

        try
        {
            await session.Transport.SendAsync(message, sendCancellation.Token);
            return true;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            _log?.Invoke($"Connection {session.ConnectionId} exceeded the send timeout.");
        }
        catch (Exception exception) when (
            exception is SocketException
                or IOException
                or ObjectDisposedException)
        {
            _log?.Invoke($"Could not send to connection {session.ConnectionId}: {exception.Message}");
        }

        if (!cancellationToken.IsCancellationRequested)
        {
            session.CloseConnection();
            Disconnect(session.ConnectionId);
        }

        return false;
    }

    private static RoomStateDto CreateRoomStateDto(MatchRoomSnapshot snapshot)
    {
        return new RoomStateDto(
            snapshot.RoomId,
            ToProtocolName(snapshot.Status),
            GetSnapshotNumber(snapshot),
            snapshot.Participants.Count,
            MatchRoom.MaximumParticipants,
            CreateResultDto(snapshot.Result));
    }

    private static GameStateDto CreateGameStateDto(MatchRoomSnapshot snapshot)
    {
        GameStateSnapshot state = snapshot.GameState
            ?? throw new InvalidOperationException("Running or finished room has no game state.");
        TimeSpan remainingTime = snapshot.MatchDuration - state.ElapsedTime;

        return new GameStateDto(
            snapshot.RoomId,
            ToProtocolName(snapshot.Status),
            GetSnapshotNumber(snapshot),
            state.Width,
            state.Height,
            state.Walls.Select(ToPointDto).ToArray(),
            state.Players.Select(player => new NetworkPlayerDto(
                player.PlayerId,
                ToPointDto(player.Position),
                ToProtocolName(player.Direction),
                player.Score,
                player.Lives,
                player.IsEliminated)).ToArray(),
            state.Ghosts.Select(ghost => new NetworkGhostDto(
                ghost.GhostId,
                ToPointDto(ghost.Position),
                ToProtocolName(ghost.Direction))).ToArray(),
            state.Pellets
                .Where(pellet => !pellet.IsCollected)
                .Select(pellet => ToPointDto(pellet.Position))
                .ToArray(),
            checked((int)Math.Max(0, remainingTime.TotalMilliseconds)),
            CreateResultDto(snapshot.Result));
    }

    private static GameResultDto? CreateResultDto(MatchResultSnapshot? result)
    {
        return result is null
            ? null
            : new GameResultDto(
                result.WinnerPlayerId,
                ToProtocolName(result.Reason),
                result.DisconnectedPlayerId,
                result.IsDraw);
    }

    private static long GetSnapshotNumber(MatchRoomSnapshot snapshot)
    {
        return snapshot.GameState is null
            ? 0
            : snapshot.GameState.ElapsedTime.Ticks / GameEngine.TickDuration.Ticks;
    }

    private static GridPointDto ToPointDto(GridPosition position) => new(position.X, position.Y);

    private static string ToProtocolName<T>(T value)
        where T : struct, Enum
    {
        return value.ToString().ToLowerInvariant();
    }

    private static bool TryParseDirection(string value, out Direction direction)
    {
        direction = value switch
        {
            "none" => Direction.None,
            "up" => Direction.Up,
            "down" => Direction.Down,
            "left" => Direction.Left,
            "right" => Direction.Right,
            _ => (Direction)(-1),
        };

        return direction != (Direction)(-1);
    }

    private sealed record Publication(
        ClientSession Session,
        Guid RoomId,
        bool IsGameOver,
        Task<bool> SendTask);

    private sealed class ClientSession
    {
        private readonly object _sync = new();
        private readonly HashSet<Guid> _gameOverSent = [];
        private Guid? _roomId;
        private bool _publicationReady;

        public ClientSession(
            Guid connectionId,
            Guid participantId,
            SocketMessageTransport transport,
            Action closeConnection)
        {
            ConnectionId = connectionId;
            ParticipantId = participantId;
            Transport = transport;
            CloseConnection = closeConnection;
        }

        public Guid ConnectionId { get; }

        public Guid ParticipantId { get; }

        public SocketMessageTransport Transport { get; }

        public Action CloseConnection { get; }

        public Guid? GetRoomId()
        {
            lock (_sync)
            {
                return _roomId;
            }
        }

        public void SetRoomId(Guid roomId)
        {
            lock (_sync)
            {
                _roomId = roomId;
                _publicationReady = false;
            }
        }

        public void EnablePublications()
        {
            lock (_sync)
            {
                _publicationReady = true;
            }
        }

        public bool IsPublicationReady()
        {
            lock (_sync)
            {
                return _publicationReady;
            }
        }

        public void ClearRoom(Guid? expectedRoomId = null)
        {
            lock (_sync)
            {
                if (expectedRoomId is null || _roomId == expectedRoomId)
                {
                    _roomId = null;
                    _publicationReady = false;
                }
            }
        }

        public bool HasGameOverBeenSent(Guid roomId)
        {
            lock (_sync)
            {
                return _gameOverSent.Contains(roomId);
            }
        }

        public void MarkGameOverSent(Guid roomId)
        {
            lock (_sync)
            {
                _gameOverSent.Add(roomId);
            }
        }
    }
}
