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
Task connectionTask = ConnectForUiAsync(networkClient);
string statusText = "Connecting";
string detailText = string.Empty;

Raylib.InitWindow(screenWidth, screenHeight, "Pac-Man PvP Race");
Raylib.SetTargetFPS(60);

try
{
    while (!Raylib.WindowShouldClose())
    {
        statusText = ToDisplayText(networkClient.State);

        while (networkClient.TryReadEvent(out PacmanNetworkEvent? networkEvent))
        {
            gameStateStore.Apply(networkEvent);

            switch (networkEvent)
            {
                case ConnectionStateChangedEvent stateChanged:
                    statusText = ToDisplayText(stateChanged.State);
                    detailText = stateChanged.Detail ?? string.Empty;
                    break;
                case MessageReceivedEvent { Message: ErrorMessage error }:
                    detailText = $"Server error: {error.Code} — {error.Message}";
                    break;
                case MessageReceivedEvent { Message: PongMessage }:
                    detailText = "Pong received";
                    break;
            }
        }

        Raylib.BeginDrawing();
        Raylib.ClearBackground(Color.Black);
        Raylib.DrawCircle(screenWidth / 2, screenHeight / 2, 50, Color.Yellow);
        Raylib.DrawText("Pac-Man PvP Race", 20, 20, 24, Color.RayWhite);
        Raylib.DrawText($"Status: {statusText}", 20, 60, 20, Color.RayWhite);
        Raylib.DrawText($"Server: {networkClient.ServerAddress}", 20, 90, 20, Color.LightGray);

        if (networkClient.ConnectionId is Guid connectionId)
        {
            Raylib.DrawText($"Connection ID: {connectionId}", 20, 120, 18, Color.LightGray);
        }

        if (!string.IsNullOrEmpty(detailText))
        {
            Raylib.DrawText(detailText, 20, 150, 18, Color.Orange);
        }

        if (gameStateStore.CurrentRoomId is Guid roomId)
        {
            Raylib.DrawText($"Room ID: {roomId}", 20, 180, 18, Color.LightGray);
            Raylib.DrawText(
                $"Room status: {gameStateStore.RoomStatus ?? "unknown"}",
                20,
                210,
                18,
                Color.LightGray);
            Raylib.DrawText(
                $"Snapshot: {gameStateStore.LastSnapshotNumber?.ToString() ?? "none"}",
                20,
                240,
                18,
                Color.LightGray);
        }

        Raylib.EndDrawing();
    }
}
finally
{
    await networkClient.DisposeAsync();
    await connectionTask;
    Raylib.CloseWindow();
}

return 0;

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
