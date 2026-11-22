using System.Text;
using Pacman.Shared;

namespace Pacman.Tests;

public sealed class ProtocolSerializerTests
{
    public static TheoryData<ProtocolMessage> Messages => new()
    {
        new HelloMessage(ProtocolConstants.CurrentVersion, "player-one"),
        new WelcomeMessage(ProtocolConstants.CurrentVersion, Guid.Parse("f74dfaa3-b763-4d0c-9be8-42a270fe3154")),
        new PingMessage(Guid.Parse("e15acd9a-bff5-4ada-af8d-e3bb60593d8d")),
        new PongMessage(Guid.Parse("e15acd9a-bff5-4ada-af8d-e3bb60593d8d")),
        new ErrorMessage("test_error", "Test error message."),
    };

    [Theory]
    [MemberData(nameof(Messages))]
    public void SerializeAndDeserialize_PreservesMessage(ProtocolMessage expected)
    {
        byte[] json = ProtocolSerializer.Serialize(expected);

        ProtocolMessage actual = ProtocolSerializer.Deserialize(json);

        Assert.Equal(expected, actual);
        Assert.Contains($"\"type\":\"{expected.Type}\"", Encoding.UTF8.GetString(json));
    }

    [Fact]
    public void Deserialize_RejectsUnknownMessageType()
    {
        byte[] json = "{\"type\":\"unknown\"}"u8.ToArray();

        Assert.Throws<ProtocolException>(() => ProtocolSerializer.Deserialize(json));
    }
}
