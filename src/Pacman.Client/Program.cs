using System.Net.Sockets;
using Pacman.Client;
using Pacman.Shared;
using Raylib_cs;

const int screenWidth = UiViewport.DesignWidth;
const int screenHeight = UiViewport.DesignHeight;

ClientLaunchOptions launchOptions;

try
{
    launchOptions = ClientLaunchOptions.Parse(args);
}
catch (ArgumentException exception)
{
    Console.Error.WriteLine(exception.Message);
    Console.Error.WriteLine(
        "Использование: dotnet run --project src/Pacman.Client -- "
        + "[--host 127.0.0.1] [--port 5000] [--name PlayerOne]");
    return 1;
}

await using var networkClient = new PacmanNetworkClient(new PacmanNetworkClientOptions(
    launchOptions.Host,
    launchOptions.Port,
    launchOptions.ClientName));
var gameStateStore = new ClientGameStateStore();
var lobbyController = new ClientLobbyController(networkClient, gameStateStore);
var inputController = new ClientInputController(networkClient, gameStateStore);
var leaderboardController = new ClientLeaderboardController(networkClient);
var achievements = new ClientAchievementsController(networkClient);
var chat = new ClientChatController(networkClient);
var gameRenderer = new GameRenderer();
var roomViewport = new LobbyRoomListViewport();
var leaderboardRenderer = new LeaderboardRenderer();
var helpOverlay = new HelpOverlayController();
Task connectionTask = ConnectForUiAsync(networkClient);
Task<bool>? lobbyActionTask = null;
Task<bool>? inputTask = null;
Task<bool>? leaderboardActionTask = null;
ClientDirectionalKeys? pendingInput = null;
using var inputCancellation = new CancellationTokenSource();
string statusText = "Connecting";
bool showLeaderboard = false;
bool closeRequested = false;

Raylib.SetConfigFlags(ConfigFlags.ResizableWindow);
Raylib.InitWindow(
    screenWidth,
    screenHeight,
    $"Pac-Man PvP Race — {launchOptions.ClientName}");
Raylib.SetExitKey(KeyboardKey.Null);
Raylib.SetTargetFPS(60);
Raylib.SetWindowMinSize(640, 480);
var uiCanvas = new UiCanvas();
var chatRenderer = new ChatRenderer();

try
{
    while (!closeRequested && !Raylib.WindowShouldClose())
    {
        statusText = ToDisplayText(networkClient.State);

        while (networkClient.TryReadEvent(out PacmanNetworkEvent? networkEvent))
        {
            if (networkEvent is MessageReceivedEvent received && ClientChatController.IsChatEvent(received))
            {
                chat.HandleEvent(networkEvent, gameStateStore);
                continue;
            }
            achievements.HandleEvent(networkEvent);
            if (networkEvent is not MessageReceivedEvent
                { Message: ErrorMessage { Code: ProtocolErrorCodes.AchievementsUnavailable } })
                lobbyController.HandleEvent(networkEvent);
            leaderboardController.HandleEvent(networkEvent);
            chat.Synchronize(gameStateStore);

            if (inputController.HandleEvent(networkEvent))
            {
                pendingInput = null;
            }

            switch (networkEvent)
            {
                case ConnectionStateChangedEvent stateChanged:
                    statusText = ToDisplayText(stateChanged.State);
                    break;
            }
        }

        if (lobbyActionTask is { IsCompleted: true })
        {
            _ = lobbyActionTask.Exception;
            lobbyActionTask = null;
        }

        if (inputTask is { IsCompleted: true })
        {
            _ = inputTask.Exception;
            inputTask = null;
        }

        if (leaderboardActionTask is { IsCompleted: true })
        {
            _ = leaderboardActionTask.Exception;
            leaderboardActionTask = null;
        }

        GameStateDto? currentGameState = gameStateStore.LastGameState;
        bool showMatchResult = gameStateStore.HasGameOverReceived;
        MatchResultViewModel? matchResult = showMatchResult
            ? MatchResultViewModelBuilder.Build(
                gameStateStore.Result,
                currentGameState,
                gameStateStore.PlayerId)
            : null;
        bool isRunningMatch = currentGameState is not null
            && !showMatchResult
            && gameStateStore.ConnectionState == NetworkConnectionState.Connected
            && string.Equals(
                gameStateStore.RoomStatus,
                "running",
                StringComparison.OrdinalIgnoreCase);

        WaitingRoomViewModel? waitingRoom = WaitingRoomViewModel.Build(
            gameStateStore.ConnectionState, gameStateStore.CurrentRoomId, gameStateStore.RoomStatus,
            showMatchResult, lobbyController.PendingAction, lobbyController.LastError);

        var viewportTransform = UiViewport.Create(Raylib.GetScreenWidth(), Raylib.GetScreenHeight());
        var pointer = viewportTransform.ToCanvas(Raylib.GetMousePosition());
        bool leftPressed = Raylib.IsMouseButtonPressed(MouseButton.Left);
        bool escapePressed = Raylib.IsKeyPressed(KeyboardKey.Escape);
        UiButton helpBack = HelpScreenRenderer.CreateBackButton(screenWidth, screenHeight);
        bool helpConsumesInput = !chat.IsOpen && helpOverlay.HandleInput(
            togglePressed: Raylib.IsKeyPressed(KeyboardKey.F1),
            escapePressed: escapePressed,
            backspacePressed: Raylib.IsKeyPressed(KeyboardKey.Backspace),
            backClicked: helpOverlay.IsOpen && leftPressed
                && LobbyPointerInput.Contains(helpBack.Bounds, pointer.X, pointer.Y));
        var roomList = lobbyController.Rooms;
        roomViewport.Synchronize(roomList.Count, lobbyController.SelectedRoomIndex);
        bool showStats = showLeaderboard || achievements.IsOpen;
        bool chatAvailable = !helpConsumesInput && !showStats && !showMatchResult
            && !lobbyController.IsActionPending && lobbyActionTask is null
            && networkClient.State == NetworkConnectionState.Connected;
        bool chatConsumesInput = chat.HandleInput(chatAvailable, Raylib.IsKeyPressed(KeyboardKey.Y),
            escapePressed, Raylib.IsKeyPressed(KeyboardKey.Backspace) || Raylib.IsKeyPressedRepeat(KeyboardKey.Backspace),
            Raylib.IsKeyPressed(KeyboardKey.Enter), Raylib.GetCharPressed);
        bool inputBlocked = helpConsumesInput || chatConsumesInput;
        UiButton achievementsButton = AchievementsRenderer.LobbyButton(
            lobbyActionTask is null && !lobbyController.IsActionPending && gameStateStore.CurrentRoomId is null);
        bool overAchievements = LobbyPointerInput.Contains(achievementsButton.Bounds, pointer.X, pointer.Y);
        if (!inputBlocked && !showStats && !showMatchResult && !isRunningMatch && waitingRoom is null)
        {
            var viewport = roomViewport.GetLayout(roomList.Count, screenWidth).ViewportBounds;
            if (LobbyPointerInput.Contains(viewport, pointer.X, pointer.Y))
                roomViewport.Scroll(roomList.Count, Raylib.GetMouseWheelMove());
        }
        LobbyPointerAction pointerAction = !inputBlocked && !showStats && !showMatchResult && !isRunningMatch
            ? LobbyPointerInput.GetAction(CreateLobbyButtons(), pointer.X, pointer.Y, leftPressed)
            : LobbyPointerAction.None;
        LeaderboardAction statsAction = showStats
            ? CreateStatsControls().GetAction(pointer.X, pointer.Y, leftPressed,
                refreshPressed: Raylib.IsKeyPressed(KeyboardKey.R),
                backPressed: escapePressed || Raylib.IsKeyPressed(KeyboardKey.Backspace),
                inputBlocked: inputBlocked)
            : LeaderboardAction.None;

        if (inputBlocked)
        {
            pendingInput = null;
        }
        else if (showStats)
        {
            pendingInput = null;
            if (statsAction == LeaderboardAction.Back)
            {
                achievements.Close();
                showLeaderboard = false;
            }
            else if (statsAction == LeaderboardAction.Refresh)
            {
                if (achievements.IsOpen)
                    _ = achievements.RefreshAsync();
                else
                    leaderboardActionTask = leaderboardController.RequestTopAsync();
            }
        }
        else if (escapePressed)
        {
            closeRequested = true;
        }
        else if (showMatchResult)
        {
            pendingInput = null;

            var back = MatchResultScreenLayout.ReturnButton(screenWidth, screenHeight);
            bool returnClicked = leftPressed && LobbyPointerInput.Contains(back.Bounds, pointer.X, pointer.Y);
            if ((Raylib.IsKeyPressed(KeyboardKey.Enter) || returnClicked)
                && lobbyController.ReturnToLobbyAfterFinishedMatch())
            {
                inputController.Reset();
                chat.Synchronize(gameStateStore);
                showMatchResult = false;
                matchResult = null;
                currentGameState = null;
            }
        }
        else if (lobbyActionTask is null && (Raylib.IsKeyPressed(KeyboardKey.L) || pointerAction == LobbyPointerAction.Leave))
        {
            pendingInput = null;
            lobbyActionTask = lobbyController.LeaveRoomAsync();
        }
        else if (isRunningMatch)
        {
            ClientDirectionalKeys pressedKeys = ReadPressedDirectionalKeys();

            if (ClientInputController.SelectDirection(pressedKeys) is not null)
            {
                pendingInput = pressedKeys;
            }

            if (inputTask is null && pendingInput is ClientDirectionalKeys nextInput)
            {
                pendingInput = null;
                inputTask = inputController.TrySendAsync(
                    nextInput,
                    inputCancellation.Token);
            }
        }
        else if (lobbyActionTask is null)
        {
            pendingInput = null;

            if (achievementsButton.Enabled && (Raylib.IsKeyPressed(KeyboardKey.G) || leftPressed && overAchievements))
            {
                _ = achievements.OpenAsync(gameStateStore.CurrentRoomId, lobbyController.IsActionPending);
            }
            else if (gameStateStore.CurrentRoomId is null
                && lobbyController.PendingAction == LobbyPendingAction.None
                && (Raylib.IsKeyPressed(KeyboardKey.T) || pointerAction == LobbyPointerAction.Scores))
            {
                showLeaderboard = true;
                leaderboardActionTask = leaderboardController.RequestTopAsync();
            }
            else if (Raylib.IsKeyPressed(KeyboardKey.C) || pointerAction == LobbyPointerAction.Create)
            {
                lobbyActionTask = lobbyController.CreateRoomAsync();
            }
            else if (Raylib.IsKeyPressed(KeyboardKey.R) || pointerAction == LobbyPointerAction.Refresh)
            {
                lobbyActionTask = lobbyController.RefreshRoomsAsync();
            }
            else if (Raylib.IsKeyPressed(KeyboardKey.Up))
            {
                lobbyController.SelectPreviousRoom();
                roomViewport.Reveal(lobbyController.Rooms.Count, lobbyController.SelectedRoomIndex);
            }
            else if (Raylib.IsKeyPressed(KeyboardKey.Down))
            {
                lobbyController.SelectNextRoom();
                roomViewport.Reveal(lobbyController.Rooms.Count, lobbyController.SelectedRoomIndex);
            }
            else if (Raylib.IsKeyPressed(KeyboardKey.Enter) || pointerAction == LobbyPointerAction.Join)
            {
                lobbyActionTask = lobbyController.JoinSelectedRoomAsync();
            }
            else if (leftPressed)
            {
                IReadOnlyList<RoomInfoDto> selectableRooms = lobbyController.Rooms;
                var roomLayout = roomViewport.GetLayout(selectableRooms.Count, screenWidth);
                int clickedIndex = roomLayout.HitTest(pointer.X, pointer.Y);
                if (clickedIndex >= 0)
                    lobbyController.SelectRoomById(selectableRooms[clickedIndex].RoomId);
            }
        }

        // An input may have started a leave request during this frame.
        waitingRoom = WaitingRoomViewModel.Build(
            gameStateStore.ConnectionState, gameStateStore.CurrentRoomId, gameStateStore.RoomStatus,
            gameStateStore.HasGameOverReceived, lobbyController.PendingAction, lobbyController.LastError);
        uiCanvas.BeginFrame();
        Raylib.ClearBackground(UiPalette.Background);

        if (helpOverlay.IsOpen)
        {
            HelpScreenRenderer.Draw(screenWidth, screenHeight, pointer);
        }
        else if (achievements.IsOpen)
        {
            AchievementsRenderer.Draw(achievements.Model, launchOptions.ClientName, CreateStatsControls(), pointer);
        }
        else if (showLeaderboard)
        {
            LeaderboardViewModel leaderboard = LeaderboardViewModelBuilder.Build(
                leaderboardController.State,
                leaderboardController.Entries,
                leaderboardController.LastError);
            leaderboardRenderer.Draw(leaderboard, screenWidth, screenHeight, CreateStatsControls(), pointer);
        }
        else if (showMatchResult && matchResult is not null)
        {
            gameRenderer.DrawMatchResult(matchResult, screenWidth, screenHeight, pointer);
        }
        else if (isRunningMatch)
        {
            gameRenderer.Draw(
                currentGameState!,
                gameStateStore.PlayerId,
                screenWidth,
                screenHeight);
        }
        else if (waitingRoom is not null)
        {
            WaitingRoomRenderer.Draw(waitingRoom, launchOptions.ClientName, screenWidth, screenHeight, chat.IsOpen);
            foreach (UiButton button in CreateLobbyButtons())
                button.Draw(LobbyPointerInput.Contains(button.Bounds, pointer.X, pointer.Y));
        }
        else
        {
            const int statusY = UiStyle.Margin + UiStyle.TitleSize + UiStyle.SmallGap;
            Raylib.DrawCircle(740, 55, 28, UiPalette.PlayerOne);
            achievementsButton.Draw(overAchievements);
            UiText.Draw("Pac-Man PvP Race", UiStyle.Margin, UiStyle.Margin, UiStyle.TitleSize, UiPalette.Heading);
            UiText.Draw($"Status: {statusText}", UiStyle.Margin, statusY, UiStyle.BodySize, UiPalette.Text);
            UiText.Draw($"Server: {networkClient.ServerAddress}", UiStyle.Margin, statusY + UiStyle.LineHeight, UiStyle.BodySize, UiPalette.SecondaryText);
            UiText.Draw($"Player name: {launchOptions.ClientName}", UiStyle.Margin, statusY + 2 * UiStyle.LineHeight, UiStyle.BodySize, UiPalette.SecondaryText);

            var connectionNotice = ConnectionNoticeViewModel.Build(networkClient.State,
                networkClient.LastError, networkClient.ServerAddress);
            if (connectionNotice is not null)
            {
                ConnectionNoticeRenderer.Draw(connectionNotice, screenWidth);
            }
            else
            {
                if (networkClient.ConnectionId is Guid connectionId)
                {
                    UiText.Draw($"Connection ID: {connectionId}", UiStyle.Margin, statusY + 3 * UiStyle.LineHeight, UiStyle.SmallSize, UiPalette.SecondaryText);
                }

                string lobbyMessage = lobbyController.LastError
                    ?? lobbyController.StatusMessage;

                if (!string.IsNullOrEmpty(lobbyMessage))
                {
                    Color messageColor = lobbyController.LastError is null ? UiPalette.SecondaryText : UiPalette.Error;
                    UiText.Draw(lobbyMessage, UiStyle.Margin, statusY + 4 * UiStyle.LineHeight, UiStyle.SmallSize, messageColor);
                }

                if (gameStateStore.CurrentRoomId is Guid roomId)
                {
                    UiText.Draw($"Current room: {roomId}", UiStyle.Margin, statusY + 5 * UiStyle.LineHeight, UiStyle.SmallSize, UiPalette.SecondaryText);
                    UiText.Draw(
                        $"Player ID: {gameStateStore.PlayerId?.ToString() ?? "pending"}",
                        UiStyle.Margin,
                        235,
                        UiStyle.SmallSize,
                        UiPalette.SecondaryText);
                    UiText.Draw(
                        $"Room status: {gameStateStore.RoomStatus ?? "unknown"}",
                        UiStyle.Margin,
                        260,
                        UiStyle.SmallSize,
                        UiPalette.SecondaryText);
                    UiText.Draw(
                        $"Snapshot: {gameStateStore.LastSnapshotNumber?.ToString() ?? "none"}",
                        UiStyle.Margin,
                        285,
                        UiStyle.SmallSize,
                        UiPalette.SecondaryText);
                }
            }

            IReadOnlyList<RoomInfoDto> rooms = lobbyController.Rooms;
            roomViewport.Synchronize(rooms.Count, lobbyController.SelectedRoomIndex);
            LobbyRoomListRenderer.Draw(rooms, lobbyController.SelectedRoomIndex,
                roomViewport.GetLayout(rooms.Count, screenWidth));

            foreach (UiButton button in CreateLobbyButtons())
            {
                button.Draw(LobbyPointerInput.Contains(button.Bounds, pointer.X, pointer.Y));
            }

            if (!chat.IsOpen)
                UiText.Draw("Wheel Scroll | Click/Arrows Select | Enter Join | F1 Help | Esc Exit",
                    146, screenHeight - UiStyle.Gap - UiStyle.CaptionSize, UiStyle.CaptionSize, UiPalette.MutedText);
        }

        if (!chat.IsOpen && !helpOverlay.IsOpen && isRunningMatch && !showLeaderboard && !achievements.IsOpen && !showMatchResult)
            UiText.DrawCentered("F1: help | L: leave match | Esc: exit",
                screenHeight - UiStyle.Gap - UiStyle.CaptionSize, UiStyle.CaptionSize, UiPalette.MutedText, screenWidth);

        if (!helpOverlay.IsOpen && !showLeaderboard && !achievements.IsOpen && !showMatchResult
            && networkClient.State == NetworkConnectionState.Connected)
            chatRenderer.Draw(chat);

        uiCanvas.EndFrame(viewportTransform);
    }
}
finally
{
    inputCancellation.Cancel();

    if (inputTask is not null)
    {
        await inputTask;
    }

    await networkClient.DisposeAsync();
    await connectionTask;
    chatRenderer.Dispose();
    uiCanvas.Dispose();
    Raylib.CloseWindow();
}

return 0;

LeaderboardControls CreateStatsControls() => LeaderboardControls.Create(screenWidth, screenHeight,
    connected: networkClient.State == NetworkConnectionState.Connected,
    requestPending: achievements.IsOpen
        ? achievements.Model.State == ClientAchievementsState.Loading
        : leaderboardController.IsRequestPending,
    actionPending: showLeaderboard && leaderboardActionTask is not null);

UiButton[] CreateLobbyButtons()
{
    bool idle = lobbyActionTask is null && !lobbyController.IsActionPending;
    bool canSend = idle && networkClient.State == NetworkConnectionState.Connected;
    bool inRoom = gameStateStore.CurrentRoomId is not null;
    return LobbyButtonBar.Create(screenWidth, screenHeight,
        canCreate: canSend && !inRoom, canRefresh: canSend,
        canViewScores: idle && !inRoom,
        canJoin: canSend && !inRoom && lobbyController.SelectedRoom is not null,
        canLeave: canSend && inRoom);
}

static ClientDirectionalKeys ReadPressedDirectionalKeys()
{
    return new ClientDirectionalKeys(
        W: Raylib.IsKeyPressed(KeyboardKey.W),
        A: Raylib.IsKeyPressed(KeyboardKey.A),
        S: Raylib.IsKeyPressed(KeyboardKey.S),
        D: Raylib.IsKeyPressed(KeyboardKey.D),
        UpArrow: Raylib.IsKeyPressed(KeyboardKey.Up),
        LeftArrow: Raylib.IsKeyPressed(KeyboardKey.Left),
        DownArrow: Raylib.IsKeyPressed(KeyboardKey.Down),
        RightArrow: Raylib.IsKeyPressed(KeyboardKey.Right));
}

static async Task ConnectForUiAsync(PacmanNetworkClient networkClient)
{
    try
    {
        await networkClient.ConnectAsync();
    }
    catch (Exception exception) when (
        exception is SocketException
            or IOException
            or ProtocolException
            or PacmanConnectionException
            or TimeoutException
            or OperationCanceledException)
    {
        // PacmanNetworkClient has already published a safe state event for the UI.
    }
}

static string ToDisplayText(NetworkConnectionState state)
{
    return state switch
    {
        NetworkConnectionState.Disconnected => "Disconnected",
        NetworkConnectionState.Connecting => "Connecting",
        NetworkConnectionState.Connected => "Connected",
        NetworkConnectionState.ConnectionError => "Connection Error",
        _ => "Disconnected",
    };
}
