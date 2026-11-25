using System.Net.Sockets;
using Pacman.Client;
using Pacman.Shared;
using Raylib_cs;

const int screenWidth = 800;
const int screenHeight = 600;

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
var gameRenderer = new GameRenderer();
var leaderboardRenderer = new LeaderboardRenderer();
Task connectionTask = ConnectForUiAsync(networkClient);
Task<bool>? lobbyActionTask = null;
Task<bool>? inputTask = null;
Task<bool>? leaderboardActionTask = null;
ClientDirectionalKeys? pendingInput = null;
using var inputCancellation = new CancellationTokenSource();
string statusText = "Connecting";
bool showLeaderboard = false;
bool closeRequested = false;

Raylib.InitWindow(
    screenWidth,
    screenHeight,
    $"Pac-Man PvP Race — {launchOptions.ClientName}");
Raylib.SetExitKey(KeyboardKey.Null);
Raylib.SetTargetFPS(60);

try
{
    while (!closeRequested && !Raylib.WindowShouldClose())
    {
        statusText = ToDisplayText(networkClient.State);

        while (networkClient.TryReadEvent(out PacmanNetworkEvent? networkEvent))
        {
            lobbyController.HandleEvent(networkEvent);
            leaderboardController.HandleEvent(networkEvent);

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

        bool escapePressed = Raylib.IsKeyPressed(KeyboardKey.Escape);

        if (showLeaderboard)
        {
            pendingInput = null;

            if (escapePressed || Raylib.IsKeyPressed(KeyboardKey.Backspace))
            {
                showLeaderboard = false;
            }
            else if (leaderboardActionTask is null
                && Raylib.IsKeyPressed(KeyboardKey.R))
            {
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

            if (Raylib.IsKeyPressed(KeyboardKey.Enter)
                && lobbyController.ReturnToLobbyAfterFinishedMatch())
            {
                inputController.Reset();
                showMatchResult = false;
                matchResult = null;
                currentGameState = null;
            }
        }
        else if (lobbyActionTask is null && Raylib.IsKeyPressed(KeyboardKey.L))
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

            if (gameStateStore.CurrentRoomId is null
                && lobbyController.PendingAction == LobbyPendingAction.None
                && Raylib.IsKeyPressed(KeyboardKey.T))
            {
                showLeaderboard = true;
                leaderboardActionTask = leaderboardController.RequestTopAsync();
            }
            else if (Raylib.IsKeyPressed(KeyboardKey.C))
            {
                lobbyActionTask = lobbyController.CreateRoomAsync();
            }
            else if (Raylib.IsKeyPressed(KeyboardKey.R))
            {
                lobbyActionTask = lobbyController.RefreshRoomsAsync();
            }
            else if (Raylib.IsKeyPressed(KeyboardKey.Up))
            {
                lobbyController.SelectPreviousRoom();
            }
            else if (Raylib.IsKeyPressed(KeyboardKey.Down))
            {
                lobbyController.SelectNextRoom();
            }
            else if (Raylib.IsKeyPressed(KeyboardKey.Enter))
            {
                lobbyActionTask = lobbyController.JoinSelectedRoomAsync();
            }
        }

        Raylib.BeginDrawing();
        Raylib.ClearBackground(UiPalette.Background);

        if (showLeaderboard)
        {
            LeaderboardViewModel leaderboard = LeaderboardViewModelBuilder.Build(
                leaderboardController.State,
                leaderboardController.Entries,
                leaderboardController.LastError);
            leaderboardRenderer.Draw(leaderboard, screenWidth, screenHeight);
        }
        else if (showMatchResult && matchResult is not null)
        {
            gameRenderer.DrawMatchResult(matchResult, screenWidth, screenHeight);
        }
        else if (isRunningMatch)
        {
            gameRenderer.Draw(
                currentGameState!,
                gameStateStore.PlayerId,
                screenWidth,
                screenHeight);
        }
        else
        {
            Raylib.DrawCircle(740, 55, 28, UiPalette.PlayerOne);
            Raylib.DrawText("Pac-Man PvP Race", 20, 20, 24, UiPalette.Heading);
            Raylib.DrawText($"Status: {statusText}", 20, 60, 20, UiPalette.Text);
            Raylib.DrawText($"Server: {networkClient.ServerAddress}", 20, 90, 20, UiPalette.SecondaryText);
            Raylib.DrawText($"Player name: {launchOptions.ClientName}", 20, 120, 20, UiPalette.SecondaryText);

            if (networkClient.ConnectionId is Guid connectionId)
            {
                Raylib.DrawText($"Connection ID: {connectionId}", 20, 150, 18, UiPalette.SecondaryText);
            }

            string lobbyMessage = lobbyController.LastError
                ?? lobbyController.StatusMessage;

            if (!string.IsNullOrEmpty(lobbyMessage))
            {
                Color messageColor = lobbyController.LastError is null ? UiPalette.SecondaryText : UiPalette.Error;
                Raylib.DrawText(lobbyMessage, 20, 180, 18, messageColor);
            }

            if (gameStateStore.CurrentRoomId is Guid roomId)
            {
                Raylib.DrawText($"Current room: {roomId}", 20, 210, 18, UiPalette.SecondaryText);
                Raylib.DrawText(
                    $"Player ID: {gameStateStore.PlayerId?.ToString() ?? "pending"}",
                    20,
                    235,
                    18,
                    UiPalette.SecondaryText);
                Raylib.DrawText(
                    $"Room status: {gameStateStore.RoomStatus ?? "unknown"}",
                    20,
                    260,
                    18,
                    UiPalette.SecondaryText);
                Raylib.DrawText(
                    $"Snapshot: {gameStateStore.LastSnapshotNumber?.ToString() ?? "none"}",
                    20,
                    285,
                    18,
                    UiPalette.SecondaryText);
            }

            Raylib.DrawText("Rooms (R to refresh):", 20, 320, 20, UiPalette.Heading);
            IReadOnlyList<RoomInfoDto> rooms = lobbyController.Rooms;

            if (rooms.Count == 0)
            {
                Raylib.DrawText("No rooms", 35, 350, 18, UiPalette.MutedText);
            }
            else
            {
                int visibleRoomCount = Math.Min(rooms.Count, 7);
                int firstVisibleRoom = Math.Clamp(
                    lobbyController.SelectedRoomIndex - visibleRoomCount + 1,
                    0,
                    rooms.Count - visibleRoomCount);

                for (int row = 0; row < visibleRoomCount; row++)
                {
                    int index = firstVisibleRoom + row;
                    RoomInfoDto room = rooms[index];
                    bool selected = index == lobbyController.SelectedRoomIndex;
                    string shortRoomId = room.RoomId.ToString("N")[..8];
                    string roomText = $"{shortRoomId}  {room.Status}  "
                        + $"{room.ParticipantCount}/{room.Capacity}";
                    Raylib.DrawText(
                        selected ? $"> {roomText}" : $"  {roomText}",
                        35,
                        350 + (row * 25),
                        18,
                        selected ? UiPalette.Highlight : UiPalette.SecondaryText);
                }
            }

            Raylib.DrawText(
                "C Create | R Refresh | T Top-Scores | Up/Down | Enter Join | L Leave | Esc Exit",
                20,
                560,
                14,
                UiPalette.MutedText);
        }

        Raylib.EndDrawing();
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
    Raylib.CloseWindow();
}

return 0;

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
