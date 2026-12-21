using System.Net;
using System.Text;
using Pacman.GameLogic;
using Pacman.Server;
using Pacman.Shared;

namespace Pacman.Tests;

public sealed class AchievementTests : IDisposable
{
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("pacman-achievements-");
    private readonly ScoreDatabase _database;
    private readonly MatchResultRepository _writer;

    public AchievementTests()
    {
        _database = new ScoreDatabase(Path.Combine(_directory.FullName, "scores.db"));
        _writer = new MatchResultRepository(_database);
    }

    public void Dispose()
    {
        _writer.Dispose();
        _directory.Delete(recursive: true);
    }

    [Fact]
    public async Task NewNameHasFiveLockedEntriesWithZeroProgress()
    {
        await _database.InitializeAsync();
        var entries = await ReadAsync();

        Assert.Equal(["first_victory", "collector", "expert_collector", "experienced_player", "champion"],
            entries.Select(e => e.Id));
        Assert.Equal([1, 100, 500, 3, 3], entries.Select(e => e.Target));
        Assert.All(entries, e =>
        {
            Assert.NotEmpty(e.Title);
            Assert.NotEmpty(e.Description);
            Assert.False(e.Unlocked);
            Assert.Equal(0, e.Current);
        });
    }

    [Theory]
    [InlineData(90, false, false)]
    [InlineData(100, true, false)]
    [InlineData(499, true, false)]
    [InlineData(500, true, true)]
    public async Task CollectorsUseBestIndividualScoreEvenInLosses(int score, bool collector, bool expert)
    {
        await _database.InitializeAsync();
        await SaveAsync(score, "loss");
        await SaveAsync(80, "loss");
        var entries = await ReadAsync();

        Assert.Equal(score, entries[1].Current);
        Assert.Equal(score, entries[2].Current);
        Assert.Equal(collector, entries[1].Unlocked);
        Assert.Equal(expert, entries[2].Unlocked);
        Assert.Equal(0, entries[0].Current);
    }

    [Fact]
    public async Task DrawAndLossCountAsMatchesButOnlyVictoryIncreasesWins()
    {
        await _database.InitializeAsync();
        await SaveAsync(100, "win");
        await SaveAsync(10, "loss");
        var before = await ReadAsync();
        Assert.Equal(2, before[3].Current);
        Assert.False(before[3].Unlocked);
        await SaveAsync(10, "draw");
        var after = await ReadAsync();
        Assert.True(after[0].Unlocked);
        Assert.Equal(3, after[3].Current);
        Assert.True(after[3].Unlocked);
        Assert.Equal(1, after[4].Current);
        Assert.False(after[4].Unlocked);
    }

    [Fact]
    public async Task ThirdVictoryUnlocksChampionIncludingForfeit()
    {
        await _database.InitializeAsync();
        await SaveAsync(30, "win");
        await SaveAsync(40, "win");
        Assert.False((await ReadAsync())[4].Unlocked);
        await SaveAsync(0, "win", reason: GameEndReason.Disconnect);
        var champion = (await ReadAsync())[4];
        Assert.Equal(3, champion.Current);
        Assert.True(champion.Unlocked);
    }

    [Fact]
    public async Task BothParticipantsWithSameNameShareOneMatch()
    {
        await _database.InitializeAsync();
        await SaveAsync(90, "loss", opponent: "Alice");
        var entries = await ReadAsync();
        Assert.Equal(1, entries[3].Current);
        Assert.Equal(1, entries[4].Current);
        Assert.Equal(100, entries[1].Current);
    }

    [Fact]
    public async Task NamesAreExactParametersAndSurviveReopeningWithoutChangingResults()
    {
        const string name = "O'Neil OR 1=1 --";
        await _database.InitializeAsync();
        await SaveAsync(500, "win", name);
        var top = new LeaderboardRepository(_database);
        var original = await top.GetTopAsync();
        var first = await ReadAsync(name);
        Assert.True(first[2].Unlocked);
        Assert.All(await ReadAsync(name.ToLowerInvariant()), e => Assert.Equal(0, e.Current));
        Assert.All(await ReadAsync(name + " "), e => Assert.Equal(0, e.Current));
        var reopened = new ScoreDatabase(_database.DatabasePath);
        await reopened.InitializeAsync();
        Assert.Equal(first, await new AchievementRepository(reopened).GetAsync(name));
        Assert.Equal(original, await top.GetTopAsync());
    }

    [Fact]
    public async Task MessagesRoundTripWithOnlyTypeInRequest()
    {
        await _database.InitializeAsync();
        byte[] request = ProtocolSerializer.Serialize(new GetAchievementsMessage());
        Assert.Equal("""{"type":"get_achievements"}""", Encoding.UTF8.GetString(request));
        Assert.IsType<GetAchievementsMessage>(ProtocolSerializer.Deserialize(request));
        var entries = await ReadAsync();
        byte[] response = ProtocolSerializer.Serialize(new AchievementsMessage(entries));
        Assert.Contains("\"type\":\"achievements\"", Encoding.UTF8.GetString(response));
        Assert.Equal(entries, Assert.IsType<AchievementsMessage>(ProtocolSerializer.Deserialize(response)).Entries);
    }

    [Fact]
    public async Task TcpUsesHelloNameAndReadsNewResultsAlongsideTopScores()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var token = timeout.Token;
        await using var server = await StartAsync(token);
        await using var first = await NetworkTestClient.ConnectAsync(server.LocalEndPoint!, "Alice", token);
        await using var second = await NetworkTestClient.ConnectAsync(server.LocalEndPoint!, "Bob", token);
        Assert.All(await RequestAsync(first, token), e => Assert.Equal(0, e.Current));

        await first.SendAsync(new CreateRoomMessage(), token);
        var created = await first.ReceiveUntilAsync<RoomCreatedMessage>(cancellationToken: token);
        await second.SendAsync(new JoinRoomMessage(created.RoomId), token);
        await first.ReceiveUntilAsync<GameStateMessage>(cancellationToken: token);
        Assert.All(await RequestAsync(first, token), e => Assert.Equal(0, e.Current));
        Assert.Equal(MatchRoomStatus.Running, server.MatchManager.GetRoomSnapshot(created.RoomId)!.Status);
        await second.SendAsync(new LeaveRoomMessage(), token);
        await first.ReceiveUntilAsync<GameOverMessage>(cancellationToken: token);
        // The server publishes game_over before committing the results and removing the room.
        while (server.MatchManager.RoomCount != 0)
            await Task.Delay(10, token);

        Assert.True((await RequestAsync(first, token))[0].Unlocked);
        Assert.False((await RequestAsync(second, token))[0].Unlocked);
        await using var returning = await NetworkTestClient.ConnectAsync(server.LocalEndPoint!, "Alice", token);
        Assert.True((await RequestAsync(returning, token))[0].Unlocked);
        await returning.SendAsync(new GetLeaderboardMessage(), token);
        var scores = await returning.ReceiveUntilAsync<LeaderboardMessage>(cancellationToken: token);
        Assert.Contains(scores.Entries, e => e.PlayerName == "Alice" && e.Result == "win");
    }

    [Theory]
    [InlineData("\"clientName\":\"Alice\"")]
    [InlineData("\"playerName\":\"Alice\"")]
    [InlineData("\"playerId\":\"00000000-0000-0000-0000-000000000001\"")]
    [InlineData("\"wins\":3")]
    [InlineData("\"score\":500")]
    [InlineData("\"current\":3")]
    public async Task TcpRejectsExtraFields(string field)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var token = timeout.Token;
        await using var server = await StartAsync(token);
        await using var client = await NetworkTestClient.ConnectAsync(server.LocalEndPoint!, "Bob", token);
        await client.SendRawJsonAsync("{\"type\":\"get_achievements\"," + field + "}", token);
        var error = Assert.IsType<ErrorMessage>(await client.Transport.ReceiveAsync(token));
        Assert.Equal(ProtocolErrorCodes.InvalidMessage, error.Code);
        Assert.Null(await client.Transport.ReceiveAsync(token));
    }

    [Fact]
    public async Task ChatAndRateLimitDoNotInterfereWithAchievementsOrLeaderboard()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        var token = timeout.Token;
        await using var server = await StartAsync(token);
        await SaveAsync(100, "win");
        await using var client = await NetworkTestClient.ConnectAsync(server.LocalEndPoint!, "Alice", token);
        for (int i = 0; i < 6; i++)
            await client.SendAsync(new SendChatMessage($"Привет {i}"), token);
        Assert.Equal(ProtocolErrorCodes.ChatRateLimited,
            (await client.ReceiveUntilAsync<ErrorMessage>(cancellationToken: token)).Code);
        Assert.True((await RequestAsync(client, token))[0].Unlocked);
        await client.SendAsync(new GetLeaderboardMessage(), token);
        var top = await client.ReceiveUntilAsync<LeaderboardMessage>(cancellationToken: token);
        Assert.Equal("Alice", top.Entries[0].PlayerName);
    }

    [Fact]
    public async Task MissingDatabaseReturnsSafeErrorAndSameConnectionCanRetry()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var token = timeout.Token;
        await using var server = await StartAsync(token);
        await using var client = await NetworkTestClient.ConnectAsync(server.LocalEndPoint!, "Alice", token);
        File.Move(_database.DatabasePath, _database.DatabasePath + ".backup");
        await client.SendAsync(new GetAchievementsMessage(), token);
        var error = await client.ReceiveUntilAsync<ErrorMessage>(cancellationToken: token);
        Assert.Equal(ProtocolErrorCodes.AchievementsUnavailable, error.Code);
        Assert.Equal("Achievements are temporarily unavailable.", error.Message);
        File.Move(_database.DatabasePath + ".backup", _database.DatabasePath);
        Assert.Equal(5, (await RequestAsync(client, token)).Length);
    }

    private Task<AchievementEntryDto[]> ReadAsync(string name = "Alice") =>
        new AchievementRepository(_database).GetAsync(name);

    private async Task SaveAsync(int score, string result, string name = "Alice", string opponent = "Bob",
        GameEndReason reason = GameEndReason.TimeExpired)
    {
        var first = new CompletedMatchPlayer(Guid.NewGuid(), name, score);
        var second = new CompletedMatchPlayer(Guid.NewGuid(), opponent,
            result == "loss" ? score + 10 : result == "draw" ? score : 10);
        Guid? winner = result switch { "win" => first.PlayerId, "loss" => second.PlayerId, _ => null };
        await _writer.SaveAsync(new CompletedMatchResult(
            Guid.NewGuid(), [first, second], winner, reason, DateTimeOffset.UtcNow));
    }

    private async Task<PacmanTcpServer> StartAsync(CancellationToken token)
    {
        await _database.InitializeAsync(token);
        var server = new PacmanTcpServer(IPAddress.Loopback, 0,
            resultRepository: _writer, leaderboardRepository: new LeaderboardRepository(_database),
            achievementRepository: new AchievementRepository(_database));
        await server.StartAsync(token);
        return server;
    }

    private static async Task<AchievementEntryDto[]> RequestAsync(NetworkTestClient client, CancellationToken token)
    {
        await client.SendAsync(new GetAchievementsMessage(), token);
        return (await client.ReceiveUntilAsync<AchievementsMessage>(cancellationToken: token)).Entries;
    }
}
