using Raylib_cs;

const int screenWidth = 800;
const int screenHeight = 600;

Raylib.InitWindow(screenWidth, screenHeight, "Pac-Man PvP Race");
Raylib.SetTargetFPS(60);

try
{
    while (!Raylib.WindowShouldClose())
    {
        Raylib.BeginDrawing();
        Raylib.ClearBackground(Color.Black);
        Raylib.DrawCircle(screenWidth / 2, screenHeight / 2, 50, Color.Yellow);
        Raylib.DrawText("Pac-Man PvP Race", 20, 20, 24, Color.RayWhite);
        Raylib.EndDrawing();
    }
}
finally
{
    Raylib.CloseWindow();
}
