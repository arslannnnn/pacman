namespace Pacman.GameLogic;

public sealed class MazeValidationException : Exception
{
    public MazeValidationException(string message)
        : base(message)
    {
    }
}
