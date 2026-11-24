using System.Text;
using Pacman.Shared;

namespace Pacman.Tests;

public sealed class GameProtocolTests
{
    public static TheoryData<ProtocolMessage> Messages => new()
    {
        new CreateRoomMessage(),
        new RoomCreatedMessage(Guid.Parse("10000000-0000-0000-0000-000000000001")),
        new ListRoomsMessage(),
        new RoomListMessage(
        [
            new RoomInfoDto(Guid.Parse("20000000-0000-0000-0000-000000000002"), "waiting", 1, 2),
        ]),
        new JoinRoomMessage(Guid.Parse("30000000-0000-0000-0000-000000000003")),
        new RoomJoinedMessage(
            Guid.Parse("30000000-0000-0000-0000-000000000003"),
            Guid.Parse("40000000-0000-0000-0000-000000000004"),
            2),
        new LeaveRoomMessage(),
        new RoomLeftMessage(Guid.Parse("50000000-0000-0000-0000-000000000005")),
        new PlayerInputMessage("left"),
        new GetLeaderboardMessage(),
        new GetLeaderboardMessage(25),
        new LeaderboardMessage(
        [
            new LeaderboardEntryDto(
                1,
                "Alice",
                120,
                "win",
                new DateTimeOffset(2026, 1, 2, 12, 0, 0, TimeSpan.Zero)),
        ]),
    };

    [Theory]
    [MemberData(nameof(Messages))]
    public void GameMessagesRoundTripThroughProtocolSerializer(ProtocolMessage expected)
    {
        byte[] json = ProtocolSerializer.Serialize(expected);

        ProtocolMessage actual = ProtocolSerializer.Deserialize(json);

        Assert.Equal(expected.GetType(), actual.GetType());
        Assert.Equal(json, ProtocolSerializer.Serialize(actual));
    }

    [Fact]
    public void LeaderboardMessagesUseDocumentedJsonShape()
    {
        string requestJson = Encoding.UTF8.GetString(
            ProtocolSerializer.Serialize(new GetLeaderboardMessage()));
        var response = new LeaderboardMessage(
        [
            new LeaderboardEntryDto(
                1,
                "Alice",
                120,
                "win",
                new DateTimeOffset(2026, 1, 2, 12, 0, 0, TimeSpan.Zero)),
        ]);
        string responseJson = Encoding.UTF8.GetString(ProtocolSerializer.Serialize(response));

        Assert.Equal("{\"type\":\"get_leaderboard\"}", requestJson);
        Assert.Equal(
            "{\"entries\":[{\"rank\":1,"
            + "\"playerName\":\"Alice\",\"score\":120,\"result\":\"win\","
            + "\"finishedAtUtc\":\"2026-01-02T12:00:00+00:00\"}],"
            + "\"type\":\"leaderboard\"}",
            responseJson);
    }
}
