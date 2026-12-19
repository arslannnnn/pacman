using System.Numerics;
using Raylib_cs;

namespace Pacman.Client;

/// <summary>Owns the fixed UI render target; window size never changes game geometry.</summary>
public sealed class UiCanvas : IDisposable
{
    private readonly RenderTexture2D _target = Raylib.LoadRenderTexture(UiViewport.DesignWidth, UiViewport.DesignHeight);

    public UiCanvas() => Raylib.SetTextureFilter(_target.Texture, TextureFilter.Bilinear);

    public void BeginFrame()
    {
        UiText.CanvasWidth = UiViewport.DesignWidth;
        Raylib.BeginTextureMode(_target);
    }

    public void EndFrame(UiViewport viewport)
    {
        Raylib.EndTextureMode();
        UiText.CanvasWidth = null;
        Raylib.BeginDrawing();
        Raylib.ClearBackground(UiPalette.Background);
        if (viewport.Scale > 0)
            Raylib.DrawTexturePro(_target.Texture,
                new Rectangle(0, 0, UiViewport.DesignWidth, -UiViewport.DesignHeight),
                new Rectangle(viewport.X, viewport.Y, viewport.Width, viewport.Height),
                Vector2.Zero, 0, Color.White);
        Raylib.EndDrawing();
    }

    public void Dispose() => Raylib.UnloadRenderTexture(_target);
}
