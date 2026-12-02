namespace Pacman.Client;

/// <summary>Local list scrolling only; never changes the selected room or server data.</summary>
public sealed class LobbyRoomListViewport
{
    public const int Capacity = 7;
    public int FirstVisible { get; private set; }
    private int _previousSelection = -1;
    private float _wheelRemainder;

    public void Synchronize(int roomCount, int selectedIndex)
    {
        FirstVisible = Math.Clamp(FirstVisible, 0, Math.Max(0, roomCount - Capacity));
        if (selectedIndex != _previousSelection) Reveal(roomCount, selectedIndex);
        _previousSelection = selectedIndex;
        if (roomCount <= Capacity) _wheelRemainder = 0;
    }

    public void Reveal(int roomCount, int selectedIndex)
    {
        if (selectedIndex < 0 || selectedIndex >= roomCount) return;
        if (selectedIndex < FirstVisible) FirstVisible = selectedIndex;
        else if (selectedIndex >= FirstVisible + Capacity) FirstVisible = selectedIndex - Capacity + 1;
        FirstVisible = Math.Clamp(FirstVisible, 0, Math.Max(0, roomCount - Capacity));
    }

    public void Scroll(int roomCount, float wheelDelta)
    {
        if (!float.IsFinite(wheelDelta) || roomCount <= Capacity) return;
        _wheelRemainder += Math.Clamp(-wheelDelta * 3, -roomCount, roomCount);
        int rows = (int)MathF.Truncate(_wheelRemainder);
        _wheelRemainder -= rows;
        FirstVisible = (int)Math.Clamp((long)FirstVisible + rows, 0, roomCount - Capacity);
        if ((FirstVisible == 0 && _wheelRemainder < 0)
            || (FirstVisible == roomCount - Capacity && _wheelRemainder > 0)) _wheelRemainder = 0;
    }

    public LobbyRoomListLayout GetLayout(int roomCount, int screenWidth) =>
        new(FirstVisible, Math.Min(Math.Max(0, roomCount), Capacity), screenWidth);
}
