using Pacman.Client;
using Pacman.Shared;

namespace Pacman.Tests;

public sealed class LeaderboardStatusViewModelTests
{
    [Fact]
    public void LoadingDoesNotShowOldScoresOrInviteDuplicateRefresh()
    {
        var model = LeaderboardViewModelBuilder.Build(ClientLeaderboardState.Loading, Entries(), null);
        var status = Assert.IsType<LeaderboardStatusViewModel>(LeaderboardStatusViewModel.Create(model));
        Assert.Empty(model.Rows);
        Assert.Equal("LOADING", status.Title);
        Assert.Equal("Waiting for the server response.", status.Hint);
        Assert.DoesNotContain("Press R", status.Hint);
    }

    [Fact]
    public void ErrorPreservesSafeMessageAndGivesRetryHint()
    {
        var model = LeaderboardViewModelBuilder.Build(ClientLeaderboardState.Error, Entries(), "The server connection was closed.");
        var status = Assert.IsType<LeaderboardStatusViewModel>(LeaderboardStatusViewModel.Create(model));
        Assert.Empty(model.Rows);
        Assert.Equal(model.Message, status.Detail);
        Assert.Contains("Press R", status.Hint);
        Assert.Contains("Esc", status.Hint);
    }

    [Fact]
    public void EmptyReadyStateExplainsWhereScoresComeFrom()
    {
        var model = LeaderboardViewModelBuilder.Build(ClientLeaderboardState.Ready, [], null);
        var status = Assert.IsType<LeaderboardStatusViewModel>(LeaderboardStatusViewModel.Create(model));
        Assert.Equal("NO SCORES YET", status.Title);
        Assert.Contains("Completed matches", status.Detail);
    }

    [Fact]
    public void PopulatedTablePreservesServerRankOrderAndFullScores()
    {
        var entries = Entries();
        var model = LeaderboardViewModelBuilder.Build(ClientLeaderboardState.Ready, entries, null);
        Assert.Null(LeaderboardStatusViewModel.Create(model));
        Assert.Equal(new[] { "7", "1" }, model.Rows.Select(row => row.Rank));
        Assert.Equal(new[] { "2147483647", "0" }, model.Rows.Select(row => row.Score));
        Assert.Equal(new[] { "LOSS", "WIN" }, model.Rows.Select(row => row.Result));
        Assert.All(model.Rows, row => Assert.Equal("2026-12-14", row.FinishedAtUtc));
        Assert.Equal(60, entries[0].PlayerName.Length);
    }

    [Theory]
    [InlineData("😀")]
    [InlineData("e\u0301")]
    [InlineData("👩‍🚀")]
    public void NameLimitKeepsWholeTextElementsAtTheEllipsis(string cluster)
    {
        string prefix = new('a', 20);
        string name = prefix + cluster + "tail";
        var entry = Entries()[0] with { PlayerName = name };

        var model = LeaderboardViewModelBuilder.Build(ClientLeaderboardState.Ready, [entry], null);

        Assert.Equal(prefix + "...", Assert.Single(model.Rows).PlayerName);
        Assert.Equal(name, entry.PlayerName);
    }

    [Fact]
    public void NameExactlyAtLimitRetainsFinalSurrogatePair()
    {
        string name = new string('a', 22) + "😀";
        var entry = Entries()[0] with { PlayerName = name };
        var model = LeaderboardViewModelBuilder.Build(ClientLeaderboardState.Ready, [entry], null);
        Assert.Equal(name, Assert.Single(model.Rows).PlayerName);
    }

    private static LeaderboardEntryDto[] Entries() =>
    [
        new(7, new string('W', 60), int.MaxValue, "loss", new(2026, 12, 15, 1, 0, 0, TimeSpan.FromHours(3))),
        new(1, "Winner", 0, "win", new(2026, 12, 15, 1, 0, 0, TimeSpan.FromHours(3))),
    ];
}
