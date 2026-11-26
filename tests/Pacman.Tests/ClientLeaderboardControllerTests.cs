using Pacman.Client;
using Pacman.Shared;

namespace Pacman.Tests;

public sealed class ClientLeaderboardControllerTests
{
    private static readonly DateTimeOffset FinishedAt =
        new(2026, 3, 4, 12, 30, 0, TimeSpan.Zero);

    [Fact]
    public async Task RequestUsesExistingTopTenMessage()
    {
        var sender = new FakeLeaderboardSender();
        var controller = new ClientLeaderboardController(sender);

        Assert.True(await controller.RequestTopAsync());

        GetLeaderboardMessage request = Assert.IsType<GetLeaderboardMessage>(
            Assert.Single(sender.Messages));
        Assert.Equal(10, request.Limit);
    }

    [Fact]
    public async Task LeaderboardResponseStoresEntries()
    {
        var controller = CreateController(out _);
        await controller.RequestTopAsync();
        LeaderboardEntryDto expected = Entry(1, "Alice", 120, "win");

        Assert.True(Receive(controller, [expected]));

        LeaderboardEntryDto actual = Assert.Single(controller.Entries);
        Assert.Equal(expected, actual);
    }

    [Fact]
    public async Task EmptyLeaderboardIsReadyWithoutError()
    {
        var controller = CreateController(out _);
        await controller.RequestTopAsync();

        Assert.True(Receive(controller, []));

        Assert.Equal(ClientLeaderboardState.Ready, controller.State);
        Assert.Empty(controller.Entries);
        Assert.Null(controller.LastError);
    }

    [Fact]
    public async Task RequestRemainsLoadingUntilResponse()
    {
        var controller = CreateController(out _);

        Assert.True(await controller.RequestTopAsync());

        Assert.Equal(ClientLeaderboardState.Loading, controller.State);
        Assert.True(controller.IsRequestPending);
    }

    [Fact]
    public async Task ResponseChangesLoadingToReady()
    {
        var controller = CreateController(out _);
        await controller.RequestTopAsync();

        Receive(controller, [Entry(1, "Alice", 10, "loss")]);

        Assert.Equal(ClientLeaderboardState.Ready, controller.State);
        Assert.False(controller.IsRequestPending);
    }

    [Fact]
    public async Task LeaderboardUnavailableProducesSafeError()
    {
        var controller = CreateController(out _);
        await controller.RequestTopAsync();

        bool handled = controller.HandleEvent(new MessageReceivedEvent(new ErrorMessage(
            ProtocolErrorCodes.LeaderboardUnavailable,
            "Internal database path must not be shown")));

        Assert.True(handled);
        Assert.Equal(ClientLeaderboardState.Error, controller.State);
        Assert.Equal("Top-Scores are temporarily unavailable.", controller.LastError);
        Assert.DoesNotContain("path", controller.LastError, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task DisconnectCancelsPendingRequest()
    {
        var controller = CreateController(out _);
        await controller.RequestTopAsync();

        Assert.True(controller.HandleEvent(new ConnectionStateChangedEvent(
            NetworkConnectionState.Disconnected,
            "socket details")));

        Assert.Equal(ClientLeaderboardState.Error, controller.State);
        Assert.False(controller.IsRequestPending);
        Assert.DoesNotContain("socket", controller.LastError!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task DuplicateRequestIsBlockedWhileResponseIsPending()
    {
        var controller = CreateController(out FakeLeaderboardSender sender);

        Assert.True(await controller.RequestTopAsync());
        Assert.False(await controller.RequestTopAsync());

        Assert.Single(sender.Messages);
    }

    [Fact]
    public async Task ManualRefreshSendsNewRequestAfterReadyResponse()
    {
        var controller = CreateController(out FakeLeaderboardSender sender);
        await controller.RequestTopAsync();
        Receive(controller, [Entry(1, "Old", 10, "loss")]);

        Assert.True(await controller.RequestTopAsync());

        Assert.Equal(2, sender.Messages.Count);
        Assert.Equal(ClientLeaderboardState.Loading, controller.State);
    }

    [Fact]
    public async Task ReopeningRequestsFreshLeaderboard()
    {
        var controller = CreateController(out FakeLeaderboardSender sender);
        await controller.RequestTopAsync();
        Receive(controller, [Entry(1, "First", 10, "win")]);
        await controller.RequestTopAsync();
        Receive(controller, [Entry(1, "Second", 20, "win")]);

        Assert.Equal(2, sender.Messages.Count);
        Assert.Equal("Second", Assert.Single(controller.Entries).PlayerName);
    }

    [Fact]
    public async Task LateResponseCanBeAcceptedWithoutChangingExternalScreenState()
    {
        var controller = CreateController(out _);
        bool screenIsOpen = true;
        await controller.RequestTopAsync();
        screenIsOpen = false;

        Receive(controller, [Entry(1, "Late", 40, "draw")]);

        Assert.False(screenIsOpen);
        Assert.Equal(ClientLeaderboardState.Ready, controller.State);
        Assert.Equal("Late", Assert.Single(controller.Entries).PlayerName);
    }

    [Fact]
    public async Task ServerOrderIsPreserved()
    {
        var controller = CreateController(out _);
        await controller.RequestTopAsync();
        LeaderboardEntryDto[] entries =
        [
            Entry(7, "Server first", 1, "loss"),
            Entry(2, "Server second", 900, "win"),
            Entry(5, "Server third", 20, "draw"),
        ];

        Receive(controller, entries);

        Assert.Equal(entries, controller.Entries);
    }

    [Fact]
    public async Task EqualNamesRemainSeparateRows()
    {
        var controller = CreateController(out _);
        await controller.RequestTopAsync();

        Receive(controller,
        [
            Entry(1, "Same", 100, "win"),
            Entry(2, "Same", 50, "loss"),
        ]);

        Assert.Equal(2, controller.Entries.Count);
        Assert.All(controller.Entries, entry => Assert.Equal("Same", entry.PlayerName));
    }

    [Fact]
    public async Task LongNameIsTruncatedOnlyInDisplayModel()
    {
        string longName = new('X', 60);
        var controller = CreateController(out _);
        await controller.RequestTopAsync();
        Receive(controller, [Entry(1, longName, 100, "win")]);

        LeaderboardViewModel view = LeaderboardViewModelBuilder.Build(
            controller.State,
            controller.Entries,
            controller.LastError);

        Assert.Equal(longName, Assert.Single(controller.Entries).PlayerName);
        string displayedName = Assert.Single(view.Rows).PlayerName;
        Assert.Equal(LeaderboardViewModelBuilder.MaximumVisibleNameLength, displayedName.Length);
        Assert.EndsWith("...", displayedName, StringComparison.Ordinal);
    }

    [Fact]
    public async Task DisplayPreparationDoesNotModifyServerLeaderboard()
    {
        var controller = CreateController(out _);
        LeaderboardEntryDto[] response =
        [
            Entry(3, "A", 30, "draw"),
            Entry(1, "B", 20, "win"),
        ];
        await controller.RequestTopAsync();
        Receive(controller, response);
        LeaderboardEntryDto[] before = controller.Entries.ToArray();

        _ = LeaderboardViewModelBuilder.Build(
            controller.State,
            controller.Entries,
            controller.LastError);

        Assert.Equal(before, controller.Entries);
        Assert.Equal([3, 1], controller.Entries.Select(entry => entry.Rank));
    }

    [Fact]
    public async Task DuplicateLeaderboardResponseIsIgnored()
    {
        var controller = CreateController(out _);
        await controller.RequestTopAsync();
        Receive(controller, [Entry(1, "First", 100, "win")]);

        bool handled = Receive(controller, [Entry(1, "Duplicate", 999, "win")]);

        Assert.False(handled);
        Assert.Equal("First", Assert.Single(controller.Entries).PlayerName);
    }

    private static ClientLeaderboardController CreateController(
        out FakeLeaderboardSender sender)
    {
        sender = new FakeLeaderboardSender();
        return new ClientLeaderboardController(sender);
    }

    private static bool Receive(
        ClientLeaderboardController controller,
        LeaderboardEntryDto[] entries)
    {
        return controller.HandleEvent(new MessageReceivedEvent(
            new LeaderboardMessage(entries)));
    }

    private static LeaderboardEntryDto Entry(
        int rank,
        string name,
        int score,
        string result)
    {
        return new LeaderboardEntryDto(rank, name, score, result, FinishedAt);
    }

    private sealed class FakeLeaderboardSender : IClientLeaderboardSender
    {
        public NetworkConnectionState State { get; set; } = NetworkConnectionState.Connected;

        public List<ProtocolMessage> Messages { get; } = [];

        public ValueTask SendAsync(
            ProtocolMessage message,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Messages.Add(message);
            return ValueTask.CompletedTask;
        }
    }
}
