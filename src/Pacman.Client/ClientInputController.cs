using System.Net.Sockets;
using Pacman.Shared;

namespace Pacman.Client;

public interface IClientInputSender
{
    NetworkConnectionState State { get; }

    ValueTask SendAsync(
        ProtocolMessage message,
        CancellationToken cancellationToken = default);
}

public readonly record struct ClientDirectionalKeys(
    bool W = false,
    bool A = false,
    bool S = false,
    bool D = false,
    bool UpArrow = false,
    bool LeftArrow = false,
    bool DownArrow = false,
    bool RightArrow = false);

public sealed class ClientInputController
{
    private readonly IClientInputSender _sender;
    private readonly ClientGameStateStore _gameStateStore;
    private readonly SemaphoreSlim _sendLock = new(1, 1);
    private readonly object _errorSync = new();
    private readonly object _stateSync = new();

    private Guid? _observedRoomId;
    private Guid? _observedPlayerId;
    private int? _observedPlayerLives;
    private long? _observedSnapshotNumber;
    private string? _lastSentDirection;
    private string? _lastError;
    private long _scopeVersion;

    public ClientInputController(
        IClientInputSender sender,
        ClientGameStateStore gameStateStore)
    {
        ArgumentNullException.ThrowIfNull(sender);
        ArgumentNullException.ThrowIfNull(gameStateStore);
        _sender = sender;
        _gameStateStore = gameStateStore;
        InitializeObservedPlayerState();
    }

    public string? LastError
    {
        get
        {
            lock (_errorSync)
            {
                return _lastError;
            }
        }
    }

    public static string? SelectDirection(ClientDirectionalKeys keys)
    {
        if (keys.W || keys.UpArrow)
        {
            return "up";
        }

        if (keys.A || keys.LeftArrow)
        {
            return "left";
        }

        if (keys.S || keys.DownArrow)
        {
            return "down";
        }

        if (keys.D || keys.RightArrow)
        {
            return "right";
        }

        return null;
    }

    public bool HandleEvent(PacmanNetworkEvent? networkEvent)
    {
        bool mustReset = networkEvent switch
        {
            ConnectionStateChangedEvent => true,
            MessageReceivedEvent
            {
                Message: RoomCreatedMessage
                    or RoomJoinedMessage
                    or RoomLeftMessage
                    or GameOverMessage,
            } => true,
            _ => false,
        };

        if (!mustReset)
        {
            return networkEvent is MessageReceivedEvent
            {
                Message: GameStateMessage { State: not null } gameState,
            }
                && ObservePlayerState(gameState.State);
        }

        Reset();

        return true;
    }

    public void Reset()
    {
        lock (_stateSync)
        {
            _observedRoomId = _gameStateStore.CurrentRoomId;
            _observedPlayerId = null;
            _observedPlayerLives = null;
            _observedSnapshotNumber = null;
            _lastSentDirection = null;
            _scopeVersion++;
        }
    }

    public async Task<bool> TrySendAsync(
        ClientDirectionalKeys keys,
        CancellationToken cancellationToken = default)
    {
        string? direction = SelectDirection(keys);

        if (direction is null)
        {
            return false;
        }

        try
        {
            await _sendLock.WaitAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            SetLastError("Player input was cancelled.");
            return false;
        }

        try
        {
            Guid? roomId = _gameStateStore.CurrentRoomId;
            long scopeVersion;
            bool canSend = _sender.State == NetworkConnectionState.Connected
                && roomId is not null
                && _gameStateStore.PlayerId is not null
                && string.Equals(
                    _gameStateStore.RoomStatus,
                    "running",
                    StringComparison.OrdinalIgnoreCase);

            lock (_stateSync)
            {
                if (roomId != _observedRoomId || !canSend)
                {
                    _lastSentDirection = null;

                    if (roomId != _observedRoomId)
                    {
                        _observedPlayerId = null;
                        _observedPlayerLives = null;
                        _observedSnapshotNumber = null;
                    }

                    _observedRoomId = roomId;
                    _scopeVersion++;
                }

                if (!canSend || direction == _lastSentDirection)
                {
                    return false;
                }

                scopeVersion = _scopeVersion;
            }

            try
            {
                await _sender.SendAsync(
                    new PlayerInputMessage(direction),
                    cancellationToken);
            }
            catch (Exception exception) when (
                exception is SocketException
                    or IOException
                    or ProtocolException
                    or PacmanConnectionException
                    or InvalidOperationException
                    or ObjectDisposedException
                    or OperationCanceledException
                    or TimeoutException)
            {
                SetLastError(exception is OperationCanceledException
                    ? "Player input was cancelled."
                    : "Could not send player input to the server.");
                return false;
            }

            lock (_stateSync)
            {
                if (_scopeVersion == scopeVersion
                    && _sender.State == NetworkConnectionState.Connected
                    && _gameStateStore.CurrentRoomId == roomId
                    && string.Equals(
                        _gameStateStore.RoomStatus,
                        "running",
                        StringComparison.OrdinalIgnoreCase))
                {
                    _lastSentDirection = direction;
                }
            }

            SetLastError(null);
            return true;
        }
        finally
        {
            _sendLock.Release();
        }
    }

    private void SetLastError(string? error)
    {
        lock (_errorSync)
        {
            _lastError = error;
        }
    }

    private void InitializeObservedPlayerState()
    {
        GameStateDto? state = _gameStateStore.LastGameState;
        Guid? playerId = _gameStateStore.PlayerId;

        if (state is null || playerId is null)
        {
            _observedRoomId = _gameStateStore.CurrentRoomId;
            return;
        }

        NetworkPlayerDto? player = state.Players.FirstOrDefault(
            candidate => candidate.PlayerId == playerId.Value);

        _observedRoomId = state.RoomId;
        _observedPlayerId = playerId;
        _observedPlayerLives = player?.Lives;
        _observedSnapshotNumber = state.SnapshotNumber;
    }

    private bool ObservePlayerState(GameStateDto state)
    {
        Guid? roomId = _gameStateStore.CurrentRoomId;
        Guid? playerId = _gameStateStore.PlayerId;

        if (roomId != state.RoomId
            || playerId is null
            || _gameStateStore.LastSnapshotNumber != state.SnapshotNumber)
        {
            return false;
        }

        NetworkPlayerDto? player = state.Players.FirstOrDefault(
            candidate => candidate.PlayerId == playerId.Value);

        if (player is null)
        {
            return false;
        }

        lock (_stateSync)
        {
            if (_observedRoomId != state.RoomId || _observedPlayerId != playerId)
            {
                _observedRoomId = state.RoomId;
                _observedPlayerId = playerId;
                _observedPlayerLives = player.Lives;
                _observedSnapshotNumber = state.SnapshotNumber;
                return false;
            }

            if (_observedSnapshotNumber is long snapshotNumber
                && state.SnapshotNumber <= snapshotNumber)
            {
                return false;
            }

            bool lostLife = _observedPlayerLives is int previousLives
                && player.Lives < previousLives;

            _observedPlayerLives = player.Lives;
            _observedSnapshotNumber = state.SnapshotNumber;

            if (!lostLife)
            {
                return false;
            }

            _lastSentDirection = null;
            _scopeVersion++;
            return true;
        }
    }
}
