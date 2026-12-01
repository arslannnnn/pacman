using Pacman.Client;
using Pacman.Shared;

namespace Pacman.Tests;

public sealed class LobbyRoomSelectionTests
{
    [Theory]
    [InlineData(0, -1, 0, 0)]
    [InlineData(3, 0, 0, 3)]
    [InlineData(10, 9, 3, 7)]
    public void HitTestingMatchesVisibleRows(int count, int selected, int first, int visible)
    {
        var layout = LobbyRoomListLayout.Create(count, selected, 800);
        Assert.Equal(first, layout.FirstVisible);
        Assert.Equal(visible, layout.VisibleCount);
        for (int row = 0; row < visible; row++)
        {
            var bounds = layout.GetRowBounds(row);
            Assert.Equal(first + row, layout.HitTest(bounds.X + 1, bounds.Y + 1));
            Assert.Equal(-1, layout.HitTest(bounds.X + 1, bounds.Y + bounds.Height));
        }
        Assert.Equal(-1, layout.HitTest(10, 356));
        Assert.Equal(-1, layout.HitTest(40, 532));
    }

    [Fact]
    public async Task SelectionUsesStableIdAndDoesNotJoinOrMutateRoomState()
    {
        await using var network = new PacmanNetworkClient(new("127.0.0.1", 5000, "selector"));
        var store = new ClientGameStateStore();
        var controller = new ClientLobbyController(network, store);
        var first = new RoomInfoDto(Guid.NewGuid(), "waiting", 1, 2);
        var second = new RoomInfoDto(Guid.NewGuid(), "waiting", 1, 2);
        controller.HandleEvent(new MessageReceivedEvent(new RoomListMessage([first, second])));
        Assert.True(controller.SelectRoomById(second.RoomId));
        Assert.Equal(second.RoomId, controller.SelectedRoom!.RoomId);
        Assert.Null(store.CurrentRoomId);
        Assert.Equal(LobbyPendingAction.None, controller.PendingAction);
        controller.HandleEvent(new MessageReceivedEvent(new RoomListMessage([second, first])));
        Assert.Equal(0, controller.SelectedRoomIndex);
        Assert.True(controller.SelectNextRoom());
        Assert.Equal(first.RoomId, controller.SelectedRoom!.RoomId);
        controller.HandleEvent(new MessageReceivedEvent(new RoomListMessage([first])));
        Assert.False(controller.SelectRoomById(second.RoomId));
        Assert.Equal(first.RoomId, controller.SelectedRoom!.RoomId);
    }

    [Theory]
    [InlineData("waiting", 2)]
    [InlineData("running", 1)]
    [InlineData("finished", 1)]
    public async Task UnavailableRoomDoesNotReplaceSelection(string status, int participants)
    {
        await using var network = new PacmanNetworkClient(new("127.0.0.1", 5000, "selector"));
        var controller = new ClientLobbyController(network, new ClientGameStateStore());
        var available = new RoomInfoDto(Guid.NewGuid(), "waiting", 1, 2);
        var unavailable = new RoomInfoDto(Guid.NewGuid(), status, participants, 2);
        controller.HandleEvent(new MessageReceivedEvent(new RoomListMessage([available, unavailable])));
        Assert.False(controller.SelectRoomById(unavailable.RoomId));
        Assert.Equal(available.RoomId, controller.SelectedRoom!.RoomId);
    }
}
