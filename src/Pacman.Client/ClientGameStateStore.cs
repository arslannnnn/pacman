using Pacman.Shared;

namespace Pacman.Client;

public sealed class ClientGameStateStore
{
    private readonly object _sync = new();

    private Guid? _currentRoomId;
    private Guid? _playerId;
    private string? _roomStatus;
    private GameStateDto? _lastGameState;
    private long? _lastSnapshotNumber;
    private GameResultDto? _result;
    private ErrorMessage? _lastServerError;
    private NetworkConnectionState _connectionState = NetworkConnectionState.Disconnected;
    private string? _lastNetworkError;
    private bool _gameOverReceived;

    public Guid? CurrentRoomId
    {
        get
        {
            lock (_sync)
            {
                return _currentRoomId;
            }
        }
    }

    public Guid? PlayerId
    {
        get
        {
            lock (_sync)
            {
                return _playerId;
            }
        }
    }

    public string? RoomStatus
    {
        get
        {
            lock (_sync)
            {
                return _roomStatus;
            }
        }
    }

    public GameStateDto? LastGameState
    {
        get
        {
            lock (_sync)
            {
                return _lastGameState is null ? null : Clone(_lastGameState);
            }
        }
    }

    public long? LastSnapshotNumber
    {
        get
        {
            lock (_sync)
            {
                return _lastSnapshotNumber;
            }
        }
    }

    public GameResultDto? Result
    {
        get
        {
            lock (_sync)
            {
                return _result is null ? null : Clone(_result);
            }
        }
    }

    public ErrorMessage? LastServerError
    {
        get
        {
            lock (_sync)
            {
                return _lastServerError;
            }
        }
    }

    public NetworkConnectionState ConnectionState
    {
        get
        {
            lock (_sync)
            {
                return _connectionState;
            }
        }
    }

    public string? LastNetworkError
    {
        get
        {
            lock (_sync)
            {
                return _lastNetworkError;
            }
        }
    }

    public bool HasGameOverReceived
    {
        get
        {
            lock (_sync)
            {
                return _gameOverReceived;
            }
        }
    }

    public bool ReturnToLobbyAfterFinishedMatch()
    {
        lock (_sync)
        {
            if (!_gameOverReceived)
            {
                return false;
            }

            ClearRoom();
            return true;
        }
    }

    public bool Apply(PacmanNetworkEvent? networkEvent)
    {
        if (networkEvent is null)
        {
            return false;
        }

        lock (_sync)
        {
            return networkEvent switch
            {
                ConnectionStateChangedEvent stateChanged => ApplyConnectionState(stateChanged),
                MessageReceivedEvent messageReceived => ApplyMessage(messageReceived.Message),
                _ => false,
            };
        }
    }

    private bool ApplyConnectionState(ConnectionStateChangedEvent stateChanged)
    {
        _connectionState = stateChanged.State;

        if (stateChanged.State is NetworkConnectionState.Connecting
            or NetworkConnectionState.Connected)
        {
            _lastNetworkError = null;
        }
        else if (!string.IsNullOrWhiteSpace(stateChanged.Detail))
        {
            _lastNetworkError = stateChanged.Detail;
        }

        return true;
    }

    private bool ApplyMessage(ProtocolMessage? message)
    {
        return message switch
        {
            RoomCreatedMessage created => ApplyRoomCreated(created),
            RoomJoinedMessage joined => ApplyRoomJoined(joined),
            RoomLeftMessage left => ApplyRoomLeft(left),
            RoomStateMessage roomState when roomState.Room is not null =>
                ApplyRoomState(roomState.Room),
            GameStateMessage gameState when gameState.State is not null =>
                ApplyGameState(gameState.State),
            GameOverMessage gameOver when gameOver.State is not null =>
                ApplyGameOver(gameOver.State),
            ErrorMessage error => ApplyError(error),
            _ => false,
        };
    }

    private bool ApplyRoomCreated(RoomCreatedMessage message)
    {
        if (message.RoomId == Guid.Empty)
        {
            return false;
        }

        SwitchRoom(message.RoomId);
        return true;
    }

    private bool ApplyRoomJoined(RoomJoinedMessage message)
    {
        if (message.RoomId == Guid.Empty || message.PlayerId == Guid.Empty)
        {
            return false;
        }

        SwitchRoom(message.RoomId);
        _playerId = message.PlayerId;
        return true;
    }

    private bool ApplyRoomLeft(RoomLeftMessage message)
    {
        if (_currentRoomId != message.RoomId)
        {
            return false;
        }

        ClearRoom();
        return true;
    }

    private bool ApplyRoomState(RoomStateDto room)
    {
        if (_currentRoomId != room.RoomId || string.IsNullOrWhiteSpace(room.Status))
        {
            return false;
        }

        if (_gameOverReceived
            || (_lastSnapshotNumber is long lastSnapshot
                && room.SnapshotNumber < lastSnapshot))
        {
            return false;
        }

        _roomStatus = room.Status;

        if (room.Result is not null)
        {
            _result = Clone(room.Result);
        }

        return true;
    }

    private bool ApplyGameState(GameStateDto state)
    {
        if (!CanAcceptGameSnapshot(state) || _gameOverReceived)
        {
            return false;
        }

        StoreSnapshot(state);

        if (state.Result is not null)
        {
            _result = Clone(state.Result);
        }

        return true;
    }

    private bool ApplyGameOver(GameStateDto state)
    {
        if (_gameOverReceived
            || !CanReadSnapshot(state)
            || (_lastSnapshotNumber is long lastSnapshot
                && state.SnapshotNumber < lastSnapshot))
        {
            return false;
        }

        StoreSnapshot(state);
        _gameOverReceived = true;

        if (state.Result is not null)
        {
            _result = Clone(state.Result);
        }

        return true;
    }

    private bool ApplyError(ErrorMessage error)
    {
        _lastServerError = error;
        _lastNetworkError = $"{error.Code}: {error.Message}";
        return true;
    }

    private bool CanAcceptGameSnapshot(GameStateDto state)
    {
        return CanReadSnapshot(state)
            && (_lastSnapshotNumber is null
                || state.SnapshotNumber > _lastSnapshotNumber.Value);
    }

    private bool CanReadSnapshot(GameStateDto state)
    {
        return _currentRoomId == state.RoomId
            && state.RoomId != Guid.Empty
            && state.SnapshotNumber >= 0
            && !string.IsNullOrWhiteSpace(state.Status)
            && state.Walls is not null
            && state.Players is not null
            && state.Ghosts is not null
            && state.RemainingPellets is not null;
    }

    private void StoreSnapshot(GameStateDto state)
    {
        _lastGameState = Clone(state);
        _lastSnapshotNumber = state.SnapshotNumber;
        _roomStatus = state.Status;
    }

    private void SwitchRoom(Guid roomId)
    {
        if (_currentRoomId == roomId)
        {
            return;
        }

        ClearRoom();
        _currentRoomId = roomId;
    }

    private void ClearRoom()
    {
        _currentRoomId = null;
        _playerId = null;
        _roomStatus = null;
        _lastGameState = null;
        _lastSnapshotNumber = null;
        _result = null;
        _gameOverReceived = false;
    }

    private static GameStateDto Clone(GameStateDto state)
    {
        return state with
        {
            Walls = state.Walls.ToArray(),
            Players = state.Players.ToArray(),
            Ghosts = state.Ghosts.ToArray(),
            RemainingPellets = state.RemainingPellets.ToArray(),
            Result = state.Result is null ? null : Clone(state.Result),
        };
    }

    private static GameResultDto Clone(GameResultDto result)
    {
        return result with { };
    }
}
