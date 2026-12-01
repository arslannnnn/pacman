using System.Net.Sockets;
using Pacman.Shared;

namespace Pacman.Client;

public enum LobbyPendingAction
{
    None,
    CreateRoom,
    RefreshRooms,
    JoinRoom,
    LeaveRoom,
}

public sealed class ClientLobbyController
{
    private readonly PacmanNetworkClient _networkClient;
    private readonly ClientGameStateStore _gameStateStore;
    private readonly object _sync = new();

    private RoomInfoDto[] _rooms = [];
    private int _selectedRoomIndex = -1;
    private LobbyPendingAction _pendingAction;
    private Guid? _expectedRoomId;
    private string? _lastError;
    private string _statusMessage = "Connect to the server to use the lobby.";

    public ClientLobbyController(
        PacmanNetworkClient networkClient,
        ClientGameStateStore gameStateStore)
    {
        ArgumentNullException.ThrowIfNull(networkClient);
        ArgumentNullException.ThrowIfNull(gameStateStore);
        _networkClient = networkClient;
        _gameStateStore = gameStateStore;
    }

    public IReadOnlyList<RoomInfoDto> Rooms
    {
        get
        {
            lock (_sync)
            {
                return Array.AsReadOnly(_rooms.ToArray());
            }
        }
    }

    public int SelectedRoomIndex
    {
        get
        {
            lock (_sync)
            {
                return _selectedRoomIndex;
            }
        }
    }

    public RoomInfoDto? SelectedRoom
    {
        get
        {
            lock (_sync)
            {
                return GetSelectedRoom();
            }
        }
    }

    public LobbyPendingAction PendingAction
    {
        get
        {
            lock (_sync)
            {
                return _pendingAction;
            }
        }
    }

    public bool IsActionPending => PendingAction != LobbyPendingAction.None;

    public string? LastError
    {
        get
        {
            lock (_sync)
            {
                return _lastError;
            }
        }
    }

    public string StatusMessage
    {
        get
        {
            lock (_sync)
            {
                return _statusMessage;
            }
        }
    }

    public async Task<bool> CreateRoomAsync(CancellationToken cancellationToken = default)
    {
        if (!TryBeginAction(
            LobbyPendingAction.CreateRoom,
            requireOutsideRoom: true,
            expectedRoomId: null))
        {
            return false;
        }

        return await SendActionAsync(new CreateRoomMessage(), cancellationToken);
    }

    public async Task<bool> RefreshRoomsAsync(CancellationToken cancellationToken = default)
    {
        if (!TryBeginAction(
            LobbyPendingAction.RefreshRooms,
            requireOutsideRoom: false,
            expectedRoomId: null))
        {
            return false;
        }

        return await SendActionAsync(new ListRoomsMessage(), cancellationToken);
    }

    public async Task<bool> JoinSelectedRoomAsync(
        CancellationToken cancellationToken = default)
    {
        Guid roomId;

        lock (_sync)
        {
            RoomInfoDto? selectedRoom = GetSelectedRoom();

            if (selectedRoom is null || !IsJoinable(selectedRoom))
            {
                _lastError = "No available room is selected.";
                return false;
            }

            roomId = selectedRoom.RoomId;
        }

        if (!TryBeginAction(
            LobbyPendingAction.JoinRoom,
            requireOutsideRoom: true,
            expectedRoomId: roomId))
        {
            return false;
        }

        return await SendActionAsync(new JoinRoomMessage(roomId), cancellationToken);
    }

    public async Task<bool> LeaveRoomAsync(CancellationToken cancellationToken = default)
    {
        Guid? roomId = _gameStateStore.CurrentRoomId;

        if (roomId is null)
        {
            SetLocalError("The client is not participating in a room.");
            return false;
        }

        if (!TryBeginAction(
            LobbyPendingAction.LeaveRoom,
            requireOutsideRoom: false,
            expectedRoomId: roomId))
        {
            return false;
        }

        return await SendActionAsync(new LeaveRoomMessage(), cancellationToken);
    }

    public bool SelectNextRoom()
    {
        lock (_sync)
        {
            return SelectRoom(step: 1);
        }
    }

    public bool SelectPreviousRoom()
    {
        lock (_sync)
        {
            return SelectRoom(step: -1);
        }
    }

    public bool SelectRoomById(Guid roomId)
    {
        lock (_sync)
        {
            if (_pendingAction != LobbyPendingAction.None || _gameStateStore.CurrentRoomId is not null)
                return false;

            int index = Array.FindIndex(_rooms, room => room.RoomId == roomId && IsJoinable(room));
            if (index < 0) return false;
            _selectedRoomIndex = index;
            return true;
        }
    }

    public bool ReturnToLobbyAfterFinishedMatch()
    {
        if (!_gameStateStore.ReturnToLobbyAfterFinishedMatch())
        {
            return false;
        }

        lock (_sync)
        {
            CompletePendingAction();
            _rooms = [];
            _selectedRoomIndex = -1;
            _lastError = null;
            _statusMessage = "Returned to lobby. Create or refresh rooms.";
        }

        return true;
    }

    public bool HandleEvent(PacmanNetworkEvent? networkEvent)
    {
        bool storeApplied = _gameStateStore.Apply(networkEvent);

        if (networkEvent is null)
        {
            return false;
        }

        lock (_sync)
        {
            bool lobbyApplied = networkEvent switch
            {
                ConnectionStateChangedEvent stateChanged =>
                    HandleConnectionState(stateChanged),
                MessageReceivedEvent { Message: RoomCreatedMessage created } =>
                    HandleRoomCreated(created),
                MessageReceivedEvent { Message: RoomJoinedMessage joined } =>
                    HandleRoomJoined(joined),
                MessageReceivedEvent { Message: RoomListMessage roomList } =>
                    HandleRoomList(roomList),
                MessageReceivedEvent { Message: RoomLeftMessage left } =>
                    HandleRoomLeft(left),
                MessageReceivedEvent { Message: ErrorMessage error } =>
                    HandleError(error),
                MessageReceivedEvent { Message: RoomStateMessage } =>
                    UpdateRoomStatusMessage(),
                MessageReceivedEvent { Message: GameStateMessage } =>
                    UpdateRoomStatusMessage(),
                MessageReceivedEvent { Message: GameOverMessage } =>
                    UpdateRoomStatusMessage(),
                _ => false,
            };

            return storeApplied || lobbyApplied;
        }
    }

    private bool TryBeginAction(
        LobbyPendingAction action,
        bool requireOutsideRoom,
        Guid? expectedRoomId)
    {
        lock (_sync)
        {
            if (_networkClient.State != NetworkConnectionState.Connected)
            {
                _lastError = "The client is not connected to the server.";
                return false;
            }

            if (_pendingAction != LobbyPendingAction.None)
            {
                _lastError = $"Action '{_pendingAction}' is still pending.";
                return false;
            }

            if (requireOutsideRoom && _gameStateStore.CurrentRoomId is not null)
            {
                _lastError = "Leave the current room before joining another one.";
                return false;
            }

            _pendingAction = action;
            _expectedRoomId = expectedRoomId;
            _lastError = null;
            _statusMessage = action switch
            {
                LobbyPendingAction.CreateRoom => "Creating room...",
                LobbyPendingAction.RefreshRooms => "Refreshing room list...",
                LobbyPendingAction.JoinRoom => "Joining selected room...",
                LobbyPendingAction.LeaveRoom => "Leaving room...",
                _ => _statusMessage,
            };
            return true;
        }
    }

    private async Task<bool> SendActionAsync(
        ProtocolMessage message,
        CancellationToken cancellationToken)
    {
        try
        {
            await _networkClient.SendAsync(message, cancellationToken);
            return true;
        }
        catch (Exception exception) when (
            exception is SocketException
                or IOException
                or InvalidOperationException
                or ObjectDisposedException
                or OperationCanceledException)
        {
            lock (_sync)
            {
                CompletePendingAction();
                _lastError = exception is OperationCanceledException
                    ? "Lobby action was cancelled."
                    : "Could not send the lobby action to the server.";
                _statusMessage = _lastError;
            }

            return false;
        }
    }

    private bool HandleConnectionState(ConnectionStateChangedEvent stateChanged)
    {
        if (stateChanged.State == NetworkConnectionState.Connected)
        {
            _lastError = null;
            _statusMessage = "Connected. Create or refresh rooms.";
        }
        else if (stateChanged.State is NetworkConnectionState.Disconnected
            or NetworkConnectionState.ConnectionError)
        {
            CompletePendingAction();
            _lastError = stateChanged.Detail ?? "The server connection was closed.";
            _statusMessage = _lastError;
        }

        return true;
    }

    private bool HandleRoomCreated(RoomCreatedMessage created)
    {
        if (_pendingAction == LobbyPendingAction.CreateRoom)
        {
            _expectedRoomId = created.RoomId;
            _statusMessage = "Room created. Waiting for player assignment...";
        }

        return true;
    }

    private bool HandleRoomJoined(RoomJoinedMessage joined)
    {
        bool completesCreate = _pendingAction == LobbyPendingAction.CreateRoom
            && _expectedRoomId == joined.RoomId;
        bool completesJoin = _pendingAction == LobbyPendingAction.JoinRoom
            && _expectedRoomId == joined.RoomId;

        if (completesCreate || completesJoin)
        {
            CompletePendingAction();
        }

        _lastError = null;
        _statusMessage = "Joined room. Waiting for the server room state...";
        return true;
    }

    private bool HandleRoomList(RoomListMessage roomList)
    {
        Guid? previouslySelectedRoomId = GetSelectedRoom()?.RoomId;
        _rooms = roomList.Rooms?.ToArray() ?? [];
        _selectedRoomIndex = FindSelectedIndex(previouslySelectedRoomId);

        if (_pendingAction == LobbyPendingAction.RefreshRooms)
        {
            CompletePendingAction();
        }

        _lastError = null;
        _statusMessage = _rooms.Length == 0
            ? "No rooms are currently available."
            : "Room list refreshed.";
        return true;
    }

    private bool HandleRoomLeft(RoomLeftMessage left)
    {
        if (_pendingAction == LobbyPendingAction.LeaveRoom
            && _expectedRoomId == left.RoomId)
        {
            CompletePendingAction();
        }

        _lastError = null;
        _statusMessage = "Left the room.";
        return true;
    }

    private bool HandleError(ErrorMessage error)
    {
        CompletePendingAction();
        _lastError = $"{error.Code}: {error.Message}";
        _statusMessage = _lastError;
        return true;
    }

    private bool UpdateRoomStatusMessage()
    {
        _statusMessage = _gameStateStore.RoomStatus switch
        {
            "waiting" => "Waiting for the second player...",
            "running" => "Match is running.",
            "finished" => "Match finished.",
            _ => _statusMessage,
        };
        return true;
    }

    private int FindSelectedIndex(Guid? preferredRoomId)
    {
        if (preferredRoomId is not null)
        {
            int preferredIndex = Array.FindIndex(
                _rooms,
                room => room.RoomId == preferredRoomId && IsJoinable(room));

            if (preferredIndex >= 0)
            {
                return preferredIndex;
            }
        }

        return Array.FindIndex(_rooms, IsJoinable);
    }

    private bool SelectRoom(int step)
    {
        if (_rooms.Length == 0 || !_rooms.Any(IsJoinable))
        {
            _selectedRoomIndex = -1;
            return false;
        }

        int index = _selectedRoomIndex;

        for (int attempt = 0; attempt < _rooms.Length; attempt++)
        {
            index = (index + step + _rooms.Length) % _rooms.Length;

            if (IsJoinable(_rooms[index]))
            {
                _selectedRoomIndex = index;
                return true;
            }
        }

        return false;
    }

    private RoomInfoDto? GetSelectedRoom()
    {
        return _selectedRoomIndex >= 0 && _selectedRoomIndex < _rooms.Length
            ? _rooms[_selectedRoomIndex]
            : null;
    }

    private static bool IsJoinable(RoomInfoDto room)
    {
        return room.Status == "waiting"
            && room.ParticipantCount < room.Capacity;
    }

    private void CompletePendingAction()
    {
        _pendingAction = LobbyPendingAction.None;
        _expectedRoomId = null;
    }

    private void SetLocalError(string message)
    {
        lock (_sync)
        {
            _lastError = message;
            _statusMessage = message;
        }
    }
}
