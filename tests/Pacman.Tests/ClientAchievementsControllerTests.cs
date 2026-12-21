using Pacman.Client;
using Pacman.Shared;

namespace Pacman.Tests;

public sealed class ClientAchievementsControllerTests
{
    private readonly Sender _sender = new();

    [Fact]
    public async Task OpeningAndRefreshingRequestOnceUntilEachResponse()
    {
        var controller = new ClientAchievementsController(_sender);
        Assert.True(await controller.OpenAsync(null, false));
        Assert.True(controller.IsOpen);
        Assert.Equal(ClientAchievementsState.Loading, controller.Model.State);
        Assert.False(await controller.RefreshAsync());
        controller.HandleEvent(new MessageReceivedEvent(new LeaderboardMessage([])));
        Assert.Equal(ClientAchievementsState.Loading, controller.Model.State);
        Assert.Equal(1, _sender.Count);

        controller.HandleEvent(Response(0));
        Assert.Equal(ClientAchievementsState.Ready, controller.Model.State);
        Assert.Equal(5, controller.Model.Entries.Count);
        Assert.All(controller.Model.Entries, entry => Assert.False(entry.Unlocked));
        Assert.True(await controller.RefreshAsync());
        controller.HandleEvent(Response(2));
        Assert.Equal(2, controller.Model.Entries[0].Current);
        Assert.Equal(2, _sender.Count);
    }

    [Fact]
    public async Task CannotOpenInRoomOrDuringLobbyAction()
    {
        var controller = new ClientAchievementsController(_sender);
        Assert.False(await controller.OpenAsync(Guid.NewGuid(), false));
        Assert.False(await controller.OpenAsync(null, true));
        Assert.False(controller.IsOpen);
        Assert.Equal(0, _sender.Count);
    }

    [Fact]
    public async Task BackReturnsToLobbyAndLateReplyCannotReopenScreen()
    {
        var controller = new ClientAchievementsController(_sender);
        await controller.OpenAsync(null, false);
        var controls = LeaderboardControls.Create(800, 600, true, true);
        Assert.Equal(LeaderboardAction.Back, controls.GetAction(0, 0, false, backPressed: true));
        controller.Close();
        controller.HandleEvent(Response(1));
        Assert.False(controller.IsOpen);
        Assert.False(await controller.RefreshAsync());
        Assert.True(await controller.OpenAsync(null, false));
        Assert.Equal(2, _sender.Count);
        Assert.Equal(ClientAchievementsState.Loading, controller.Model.State);
    }

    [Fact]
    public async Task ReopeningDuringLoadingKeepsOnePendingRequest()
    {
        var controller = new ClientAchievementsController(_sender);
        await controller.OpenAsync(null, false);
        controller.Close();
        await controller.OpenAsync(null, false);
        Assert.True(controller.IsOpen);
        Assert.Equal(1, _sender.Count);
        controller.HandleEvent(Response(2));
        Assert.Equal(ClientAchievementsState.Ready, controller.Model.State);
    }

    [Fact]
    public async Task DisconnectClearsLoadingAndIgnoresQueuedResponse()
    {
        var controller = new ClientAchievementsController(_sender);
        await controller.OpenAsync(null, false);
        _sender.State = NetworkConnectionState.Disconnected;
        controller.HandleEvent(new ConnectionStateChangedEvent(_sender.State));
        controller.HandleEvent(Response(1));
        Assert.Equal(ClientAchievementsState.Error, controller.Model.State);
        Assert.Empty(controller.Model.Entries);
        Assert.False(await controller.RefreshAsync());
        Assert.Equal(1, _sender.Count);
    }

    [Fact]
    public async Task ServerErrorIsSafeAndRetryable()
    {
        var controller = new ClientAchievementsController(_sender);
        await controller.OpenAsync(null, false);
        controller.HandleEvent(new MessageReceivedEvent(
            new ErrorMessage(ProtocolErrorCodes.AchievementsUnavailable, "private details")));
        Assert.Equal(ClientAchievementsState.Error, controller.Model.State);
        Assert.DoesNotContain("private", controller.Model.Error!);
        Assert.True(await controller.RefreshAsync());
        controller.HandleEvent(Response(1));
        Assert.Null(controller.Model.Error);
    }

    [Fact]
    public async Task SendFailureDoesNotEscapeOrLeaveLoadingState()
    {
        var controller = new ClientAchievementsController(new Sender { Fail = true });
        Assert.False(await controller.OpenAsync(null, false));
        Assert.Equal(ClientAchievementsState.Error, controller.Model.State);
        Assert.DoesNotContain("private", controller.Model.Error!);
    }

    [Fact]
    public async Task MalformedEntriesDoNotReachRenderer()
    {
        var controller = new ClientAchievementsController(_sender);
        await controller.OpenAsync(null, false);
        controller.HandleEvent(new MessageReceivedEvent(new AchievementsMessage([])));
        Assert.Equal(ClientAchievementsState.Error, controller.Model.State);
        Assert.Empty(controller.Model.Entries);
    }

    [Theory]
    [InlineData(800, 600)]
    [InlineData(640, 480)]
    public void ScaledLobbyButtonHasSeparatePointerTarget(int width, int height)
    {
        var viewport = UiViewport.Create(width, height);
        var button = AchievementsRenderer.LobbyButton(true);
        var point = viewport.ToCanvas(new(550 * viewport.Scale, 36 * viewport.Scale));
        Assert.True(LobbyPointerInput.Contains(button.Bounds, point.X, point.Y));
        Assert.True(button.Bounds.X + button.Bounds.Width < 740 - 28);
        Assert.True(button.Bounds.Y + button.Bounds.Height < 60);
        var buttons = LobbyButtonBar.Create(800, 600, true, true, true, true, true);
        Assert.Equal(LobbyPointerAction.None, LobbyPointerInput.GetAction(buttons, point.X, point.Y, true));
    }

    private static MessageReceivedEvent Response(int current) =>
        new(new AchievementsMessage(Enumerable.Range(1, 5)
            .Select(i => new AchievementEntryDto($"id{i}", $"Title {i}", "Description", current, 3, false))
            .ToArray()));

    private sealed class Sender : IClientAchievementsSender
    {
        public NetworkConnectionState State { get; set; } = NetworkConnectionState.Connected;
        public int Count { get; private set; }
        public bool Fail { get; init; }

        public ValueTask SendAsync(ProtocolMessage message, CancellationToken cancellationToken)
        {
            Assert.IsType<GetAchievementsMessage>(message);
            Count++;
            return Fail ? ValueTask.FromException(new IOException("private details")) : ValueTask.CompletedTask;
        }
    }
}
