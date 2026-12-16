using Pacman.Client;
using Pacman.Shared;

namespace Pacman.Tests;

public sealed class LeaderboardControlsTests
{
    [Theory]
    [InlineData(640, 480)]
    [InlineData(800, 600)]
    [InlineData(1280, 720)]
    public void ButtonsFitBetweenSummaryAndFooter(int width, int height)
    {
        var layout = LeaderboardScreenLayout.Create(width, height)!;
        var controls = LeaderboardControls.Create(width, height, true, false);
        foreach (var button in new[] { controls.Refresh, controls.Back })
        {
            Assert.True(button.Bounds.X >= 0 && button.Bounds.X + button.Bounds.Width <= width);
            Assert.True(button.Bounds.Y > layout.SummaryY + UiStyle.CaptionSize);
            Assert.True(button.Bounds.Y + button.Bounds.Height < layout.FooterY);
        }
        Assert.True(controls.Refresh.Bounds.X + controls.Refresh.Bounds.Width < controls.Back.Bounds.X);
    }

    [Fact]
    public void HoverAndOutsideClicksDoNotTriggerActions()
    {
        var controls = Create();
        var bounds = controls.Refresh.Bounds;
        Assert.Equal(LeaderboardAction.None, controls.GetAction(bounds.X + 1, bounds.Y + 1, false));
        Assert.Equal(LeaderboardAction.None, controls.GetAction(0, 0, true));
        Assert.Equal(LeaderboardAction.None, controls.GetAction(bounds.X + bounds.Width, bounds.Y, true));
    }

    [Theory]
    [InlineData(false, false, false)]
    [InlineData(true, true, false)]
    [InlineData(true, false, true)]
    public void DisabledRefreshIgnoresMouseAndKeyboardButBackRemainsAvailable(bool connected, bool pending, bool actionPending)
    {
        var controls = LeaderboardControls.Create(800, 600, connected, pending, actionPending);
        Assert.False(controls.Refresh.Enabled);
        Assert.Equal(LeaderboardAction.None, Click(controls, controls.Refresh));
        Assert.Equal(LeaderboardAction.None, controls.GetAction(0, 0, false, refreshPressed: true));
        Assert.Equal(LeaderboardAction.Back, Click(controls, controls.Back));
        Assert.Equal(LeaderboardAction.Back, controls.GetAction(0, 0, false, backPressed: true));
        if (pending) Assert.Equal("Loading...", controls.Refresh.Label);
    }

    [Fact]
    public void BackHasPriorityOverSimultaneousRefresh()
    {
        var controls = Create();
        Assert.Equal(LeaderboardAction.Back, controls.GetAction(controls.Refresh.Bounds.X + 1,
            controls.Refresh.Bounds.Y + 1, true, refreshPressed: true, backPressed: true));
        Assert.Equal(LeaderboardAction.Back, controls.GetAction(controls.Back.Bounds.X + 1,
            controls.Back.Bounds.Y + 1, true, refreshPressed: true));
    }

    [Fact]
    public void HelpConsumesRefreshAndBackIncludingClosingFrame()
    {
        var help = new HelpOverlayController();
        var controls = Create();
        foreach (bool blocked in new[] { help.HandleInput(togglePressed: true), help.HandleInput(escapePressed: true) })
        {
            Assert.True(blocked);
            Assert.Equal(LeaderboardAction.None, controls.GetAction(controls.Refresh.Bounds.X + 1,
                controls.Refresh.Bounds.Y + 1, true, refreshPressed: true, backPressed: true, inputBlocked: blocked));
        }
        Assert.Equal(LeaderboardAction.Refresh, controls.GetAction(0, 0, false, refreshPressed: true));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MouseAndKeyboardRefreshUseExistingRequestAndBlockDuplicates(bool keyboard)
    {
        var sender = new Sender();
        var controller = new ClientLeaderboardController(sender);
        var controls = Create();
        var action = keyboard ? controls.GetAction(0, 0, false, refreshPressed: true) : Click(controls, controls.Refresh);
        Assert.Equal(LeaderboardAction.Refresh, action);
        Assert.True(await controller.RequestTopAsync());
        var pending = LeaderboardControls.Create(800, 600, true, controller.IsRequestPending);
        Assert.Equal(LeaderboardAction.None, Click(pending, pending.Refresh));
        Assert.Equal(LeaderboardAction.Back, Click(pending, pending.Back));
        Assert.False(await controller.RequestTopAsync());
        var request = Assert.IsType<GetLeaderboardMessage>(Assert.Single(sender.Messages));
        Assert.Equal(ClientLeaderboardController.RequestedLimit, request.Limit);
        Assert.True(controller.HandleEvent(new MessageReceivedEvent(new LeaderboardMessage([]))));
        var ready = LeaderboardControls.Create(800, 600, true, controller.IsRequestPending);
        Assert.Equal(LeaderboardAction.Refresh, Click(ready, ready.Refresh));
    }

    [Fact]
    public async Task ErrorAllowsRetryWhenConnectionIsStillAvailable()
    {
        var controller = new ClientLeaderboardController(new Sender());
        await controller.RequestTopAsync();
        controller.HandleEvent(new MessageReceivedEvent(new ErrorMessage(ProtocolErrorCodes.LeaderboardUnavailable, "unavailable")));
        Assert.Equal(ClientLeaderboardState.Error, controller.State);
        var controls = LeaderboardControls.Create(800, 600, true, controller.IsRequestPending);
        Assert.Equal(LeaderboardAction.Refresh, Click(controls, controls.Refresh));
    }

    private static LeaderboardControls Create() => LeaderboardControls.Create(800, 600, true, false);

    [Fact]
    public void DisabledRetryDoesNotAdvertiseRefreshInErrorPanel()
    {
        var controls = LeaderboardControls.Create(800, 600, false, false);
        var model = LeaderboardViewModelBuilder.Build(ClientLeaderboardState.Error, null, "The server connection was closed.");
        var status = LeaderboardStatusViewModel.Create(model, controls.Refresh.Enabled)!;
        Assert.DoesNotContain("Press R", status.Hint);
        Assert.Contains("lobby", status.Hint);
    }

    private static LeaderboardAction Click(LeaderboardControls controls, UiButton button) =>
        controls.GetAction(button.Bounds.X + 1, button.Bounds.Y + 1, true);

    private sealed class Sender : IClientLeaderboardSender
    {
        public NetworkConnectionState State => NetworkConnectionState.Connected;
        public List<ProtocolMessage> Messages { get; } = [];
        public ValueTask SendAsync(ProtocolMessage message, CancellationToken cancellationToken = default)
        {
            Messages.Add(message);
            return ValueTask.CompletedTask;
        }
    }
}
