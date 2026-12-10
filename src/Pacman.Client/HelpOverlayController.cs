namespace Pacman.Client;

/// <summary>Consumes the opening, visible and closing frames to prevent input reaching the screen underneath.</summary>
public sealed class HelpOverlayController
{
    public bool IsOpen { get; private set; }

    public bool HandleInput(bool togglePressed = false, bool escapePressed = false,
        bool backspacePressed = false, bool backClicked = false)
    {
        if (IsOpen)
        {
            if (togglePressed || escapePressed || backspacePressed || backClicked)
                IsOpen = false;
            return true;
        }

        if (!togglePressed) return false;
        IsOpen = true;
        return true;
    }
}
