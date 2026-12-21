using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net.Sockets;
using Microsoft.Data.Sqlite;
using Pacman.GameLogic;
using Pacman.Shared;

namespace Pacman.Server;

public sealed class GameSessionCoordinator
{
    private static readonly TimeSpan DefaultSendTimeout = TimeSpan.FromMilliseconds(500);

    private readonly ConcurrentDictionary<Guid, ClientSession> _connections = new();
    private readonly ConcurrentDictionary<Guid, ConcurrentDictionary<Guid, string>>
        _roomPlayerNames = new();
    private readonly ConcurrentDictionary<Guid, Lazy<Task<bool>>> _resultPersistenceTasks = new();
    private readonly TimeSpan _sendTimeout;
    private readonly Action<string>? _log;
    private readonly IMatchResultRepository? _resultRepository;
    private readonly LeaderboardRepository? _leaderboardRepository;
    private readonly AchievementRepository? _achievementRepository;

    public GameSessionCoordinator(
        MatchManager? matchManager = null,
        TimeSpan? sendTimeout = null,
        Action<string>? log = null,
        IMatchResultRepository? resultRepository = null,
        LeaderboardRepository? leaderboardRepository = null,
        AchievementRepository? achievementRepository = null)
    {
        MatchManager = matchManager ?? new MatchManager();
        _sendTimeout = sendTimeout ?? DefaultSendTimeout;
        _log = log;
        _resultRepository = resultRepository;
        _leaderboardRepository = leaderboardRepository;
        _achievementRepository = achievementRepository;
    }

    public MatchManager MatchManager { get; }

    public Guid RegisterConnection(
        Guid connectionId,
        SocketMessageTransport transport,
        Action closeConnection,
        string playerName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(playerName);
        var session = new ClientSession(
            connectionId,
            Guid.NewGuid(),
            transport,
            closeConnection,
            playerName);

        if (!_connections.TryAdd(connectionId, session))
        {
            throw new InvalidOperationException($"Connection {connectionId} is already registered.");
        }

        return session.ParticipantId;
    }

    public async Task DisconnectAsync(Guid connectionId)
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

            if (snapshot?.Status == MatchRoomStatus.Waiting)
            {
                RemoveRoomPlayerName(roomId.Value, session.ParticipantId);

                if (snapshot.Participants.Count == 0)
                {
                    MatchManager.TryRemoveEmptyRoom(roomId.Value);
                    RemoveRoomTracking(roomId.Value);
                }
            }
            else if (snapshot?.Status == MatchRoomStatus.Finished
                && !_connections.Values.Any(
                    connection => connection.GetRoomId() == roomId.Value))
            {
                await EnsureResultPersistenceAttemptedAsync(snapshot);
                RemoveFinishedRoom(roomId.Value, []);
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
            case SendChatMessage chat:
                await HandleChatAsync(session, chat.Text, cancellationToken);
                break;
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
            case GetLeaderboardMessage getLeaderboard:
                await HandleGetLeaderboardAsync(session, getLeaderboard, cancellationToken);
                break;
            case GetAchievementsMessage:
                await HandleGetAchievementsAsync(session, cancellationToken);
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

            if (remainingSessions.All(session => session.HasGameOverBeenSent(roomId)))
            {
                MatchRoomSnapshot? snapshot = MatchManager.GetRoomSnapshot(roomId);

                if (snapshot is not null)
                {
                    await EnsureResultPersistenceAttemptedAsync(snapshot);
                }

                RemoveFinishedRoom(roomId, remainingSessions);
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
        AddRoomPlayerName(roomId, participant.PlayerId, session.PlayerName);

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
        // Register the verified hello name before JoinRoom can start the engine.
        // This closes the small race where a very short match could finish before
        // the second participant's name was available for persistence.
        AddRoomPlayerName(roomId, session.ParticipantId, session.PlayerName);
        RoomJoinResult result = MatchManager.JoinRoom(roomId, session.ParticipantId);

        if (result != RoomJoinResult.Joined)
        {
            RemoveRoomPlayerName(roomId, session.ParticipantId);
            await SendJoinErrorAsync(session, result, cancellationToken);
            return;
        }

        session.SetRoomId(roomId);
        MatchRoomSnapshot snapshot = MatchManager.GetRoomSnapshot(roomId)!;
        ParticipantSnapshot participant = snapshot.Participants.Single(
            item => item.ParticipantId == session.ParticipantId);
        AddRoomPlayerName(roomId, participant.PlayerId, session.PlayerName);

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

        if (snapshot?.Status == MatchRoomStatus.Waiting)
        {
            RemoveRoomPlayerName(roomId.Value, session.ParticipantId);

            if (snapshot.Participants.Count == 0)
            {
                MatchManager.TryRemoveEmptyRoom(roomId.Value);
                RemoveRoomTracking(roomId.Value);
            }
        }
        else if (snapshot?.Status == MatchRoomStatus.Finished)
        {
            await EnsureResultPersistenceAttemptedAsync(snapshot);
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

    private async Task HandleChatAsync(ClientSession sender, string? text, CancellationToken token)
    {
        if (!ChatText.TryNormalize(text, out string body))
        {
            await SendErrorAsync(sender, ProtocolErrorCodes.InvalidChatMessage,
                "Enter 1 to 150 characters on one line.", token);
            return;
        }

        if (!sender.TryAcceptChat())
        {
            await SendErrorAsync(sender, ProtocolErrorCodes.ChatRateLimited,
                "Send at most 5 messages in 3 seconds.", token);
            return;
        }

        Guid? roomId = sender.GetRoomId();
        MatchRoomSnapshot? room = roomId is Guid id ? MatchManager.GetRoomSnapshot(id) : null;
        if (roomId.HasValue && (room is null || room.Status == MatchRoomStatus.Finished
            || !room.Participants.Any(p => p.ParticipantId == sender.ParticipantId)))
        {
            await SendErrorAsync(sender, ProtocolErrorCodes.RoomFinished, "Room chat is closed.", token);
            return;
        }

        var message = new ChatMessage(sender.PlayerName, body, roomId is null ? "lobby" : "room",
            roomId, DateTimeOffset.UtcNow);
        var recipients = _connections.Values.Where(session => session.CanReceiveChat(roomId)
            && (room is null || room.Participants.Any(p => p.ParticipantId == session.ParticipantId))).ToArray();
        var options = new ParallelOptions { MaxDegreeOfParallelism = 16, CancellationToken = token };
        await Parallel.ForEachAsync(recipients, options, async (recipient, ct) =>
        {
            if (sender.CanReceiveChat(roomId) && recipient.CanReceiveChat(roomId)
                && _connections.ContainsKey(recipient.ConnectionId))
                await SendWithTimeoutAsync(recipient, message, ct);
        });
    }

    private async Task HandleGetAchievementsAsync(ClientSession session, CancellationToken cancellationToken)
    {
        AchievementEntryDto[]? entries = null;
        if (_achievementRepository is not null)
        {
            try
            {
                entries = await _achievementRepository.GetAsync(session.PlayerName, cancellationToken);
            }
            catch (Exception exception) when (exception is SqliteException or IOException
                or UnauthorizedAccessException or InvalidCastException or OverflowException)
            {
                _log?.Invoke($"Не удалось прочитать достижения: {exception.Message}");
            }
        }

        if (entries is null)
        {
            await SendErrorAsync(session, ProtocolErrorCodes.AchievementsUnavailable,
                "Achievements are temporarily unavailable.", cancellationToken);
            return;
        }

        await SendWithTimeoutAsync(session, new AchievementsMessage(entries), cancellationToken);
    }

    private async Task HandleGetLeaderboardAsync(
        ClientSession session,
        GetLeaderboardMessage request,
        CancellationToken cancellationToken)
    {
        int limit = request.Limit ?? LeaderboardRepository.DefaultLimit;

        if (limit is < 1 or > LeaderboardRepository.MaximumLimit)
        {
            await SendErrorAsync(
                session,
                ProtocolErrorCodes.InvalidLimit,
                $"Leaderboard limit must be between 1 and {LeaderboardRepository.MaximumLimit}.",
                cancellationToken);
            return;
        }

        if (_leaderboardRepository is null)
        {
            await SendLeaderboardUnavailableAsync(session, cancellationToken);
            return;
        }

        try
        {
            IReadOnlyList<LeaderboardEntry> entries =
                await _leaderboardRepository.GetTopAsync(limit, cancellationToken);
            var message = new LeaderboardMessage(entries
                .Select(entry => new LeaderboardEntryDto(
                    entry.Rank,
                    entry.PlayerName,
                    entry.Score,
                    entry.Result,
                    entry.FinishedAtUtc))
                .ToArray());
            await SendWithTimeoutAsync(session, message, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception) when (
            exception is SqliteException
                or IOException
                or UnauthorizedAccessException
                or InvalidDataException)
        {
            _log?.Invoke(
                $"Не удалось прочитать Top-Scores: "
                + $"{exception.GetType().Name}: {exception.Message}");
            await SendLeaderboardUnavailableAsync(session, cancellationToken);
        }
    }

    private Task SendLeaderboardUnavailableAsync(
        ClientSession session,
        CancellationToken cancellationToken)
    {
        return SendErrorAsync(
            session,
            ProtocolErrorCodes.LeaderboardUnavailable,
            "The leaderboard is temporarily unavailable.",
            cancellationToken);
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
            await DisconnectAsync(session.ConnectionId);
        }

        return false;
    }

    private void AddRoomPlayerName(Guid roomId, Guid playerId, string playerName)
    {
        ConcurrentDictionary<Guid, string> names = _roomPlayerNames.GetOrAdd(
            roomId,
            static _ => new ConcurrentDictionary<Guid, string>());
        names[playerId] = playerName;
    }

    private void RemoveRoomPlayerName(Guid roomId, Guid playerId)
    {
        if (_roomPlayerNames.TryGetValue(roomId, out ConcurrentDictionary<Guid, string>? names))
        {
            names.TryRemove(playerId, out _);

            if (names.IsEmpty)
            {
                _roomPlayerNames.TryRemove(roomId, out _);
            }
        }
    }

    private async Task<bool> EnsureResultPersistenceAttemptedAsync(
        MatchRoomSnapshot snapshot)
    {
        if (_resultRepository is null)
        {
            return true;
        }

        Lazy<Task<bool>> persistence = _resultPersistenceTasks.GetOrAdd(
            snapshot.RoomId,
            _ => new Lazy<Task<bool>>(
                () => PersistResultCoreAsync(snapshot),
                LazyThreadSafetyMode.ExecutionAndPublication));
        return await persistence.Value;
    }

    private async Task<bool> PersistResultCoreAsync(MatchRoomSnapshot snapshot)
    {
        try
        {
            if (snapshot.Status != MatchRoomStatus.Finished)
            {
                throw new InvalidOperationException(
                    $"Room {snapshot.RoomId} does not contain a completed match result.");
            }

            GameStateSnapshot gameState = snapshot.GameState
                ?? throw new InvalidOperationException(
                    $"Room {snapshot.RoomId} does not contain game state.");
            MatchResultSnapshot matchResult = gameState.Result
                ?? throw new InvalidOperationException(
                    $"Room {snapshot.RoomId} does not contain a completed match result.");
            IMatchResultRepository repository = _resultRepository
                ?? throw new InvalidOperationException("Match result repository is unavailable.");

            if (!_roomPlayerNames.TryGetValue(
                    snapshot.RoomId,
                    out ConcurrentDictionary<Guid, string>? playerNames))
            {
                throw new InvalidOperationException(
                    $"Player names for room {snapshot.RoomId} are unavailable.");
            }

            CompletedMatchPlayer[] players = gameState.Players
                .Select(player => new CompletedMatchPlayer(
                    player.PlayerId,
                    playerNames.TryGetValue(player.PlayerId, out string? playerName)
                        ? playerName
                        : throw new InvalidOperationException(
                            $"Player name for {player.PlayerId} is unavailable."),
                    player.Score))
                .ToArray();
            var result = new CompletedMatchResult(
                snapshot.RoomId,
                players,
                matchResult.WinnerPlayerId,
                matchResult.Reason,
                DateTimeOffset.UtcNow);

            await repository.SaveAsync(result, CancellationToken.None);
            return true;
        }
        catch (Exception exception)
        {
            _log?.Invoke(
                $"Не удалось сохранить результат комнаты {snapshot.RoomId}: "
                + $"{exception.GetType().Name}: {exception.Message}");
            return false;
        }
    }

    private void RemoveFinishedRoom(
        Guid roomId,
        IReadOnlyCollection<ClientSession> remainingSessions)
    {
        if (!MatchManager.TryRemoveFinishedRoom(roomId))
        {
            return;
        }

        foreach (ClientSession session in remainingSessions)
        {
            session.ClearRoom(roomId);
        }

        RemoveRoomTracking(roomId);
    }

    private void RemoveRoomTracking(Guid roomId)
    {
        _roomPlayerNames.TryRemove(roomId, out _);
        _resultPersistenceTasks.TryRemove(roomId, out _);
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
        private readonly Queue<long> _chatTimes = new();
        private Guid? _roomId;
        private bool _publicationReady;

        public ClientSession(
            Guid connectionId,
            Guid participantId,
            SocketMessageTransport transport,
            Action closeConnection,
            string playerName)
        {
            ConnectionId = connectionId;
            ParticipantId = participantId;
            Transport = transport;
            CloseConnection = closeConnection;
            PlayerName = playerName;
        }

        public Guid ConnectionId { get; }

        public Guid ParticipantId { get; }

        public string PlayerName { get; }

        public SocketMessageTransport Transport { get; }

        public Action CloseConnection { get; }

        public bool TryAcceptChat()
        {
            lock (_sync)
            {
                long now = Stopwatch.GetTimestamp();
                while (_chatTimes.TryPeek(out long oldest)
                    && Stopwatch.GetElapsedTime(oldest, now) >= TimeSpan.FromSeconds(3))
                    _chatTimes.Dequeue();

                if (_chatTimes.Count >= 5) return false;
                _chatTimes.Enqueue(now);
                return true;
            }
        }

        public bool CanReceiveChat(Guid? roomId)
        {
            lock (_sync)
            {
                return _roomId == roomId && (roomId is null
                    || (_publicationReady && !_gameOverSent.Contains(roomId.Value)));
            }
        }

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
