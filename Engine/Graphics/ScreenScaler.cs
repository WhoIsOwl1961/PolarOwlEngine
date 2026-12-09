using System.Numerics;

namespace Engine.Graphics;

/// <summary>
/// Виртуальное разрешение: игра рисуется в фиксированном размере (например 1280×720)
/// и вписывается в окно любого размера без искажений. Лишнее место — полосы по краям.
/// </summary>
public sealed class ScreenScaler
{
    internal ScreenScaler(int virtualWidth, int virtualHeight, bool integerScaling)
    {
        VirtualWidth = virtualWidth;
        VirtualHeight = virtualHeight;
        IntegerScaling = integerScaling;
        Update(virtualWidth, virtualHeight);
    }

    public int VirtualWidth { get; }

    public int VirtualHeight { get; }

    public bool IntegerScaling { get; }

    /// <summary>Размер окна в пикселях.</summary>
    public int FramebufferWidth { get; private set; }

    public int FramebufferHeight { get; private set; }

    /// <summary>Область окна, где рисуется игра (координаты OpenGL: X слева, Y снизу).</summary>
    public int ViewportX { get; private set; }

    public int ViewportY { get; private set; }

    public int ViewportWidth { get; private set; }

    public int ViewportHeight { get; private set; }

    /// <summary>Во сколько раз игра увеличена на экране.</summary>
    public float Scale { get; private set; } = 1f;

    internal void Update(int framebufferWidth, int framebufferHeight)
    {
        FramebufferWidth = framebufferWidth;
        FramebufferHeight = framebufferHeight;
        if (framebufferWidth <= 0 || framebufferHeight <= 0)
            return; // окно свёрнуто

        float scale = MathF.Min((float)framebufferWidth / VirtualWidth, (float)framebufferHeight / VirtualHeight);
        if (IntegerScaling && scale >= 1f)
            scale = MathF.Floor(scale);

        Scale = scale;
        ViewportWidth = Math.Max(1, (int)MathF.Round(VirtualWidth * scale));
        ViewportHeight = Math.Max(1, (int)MathF.Round(VirtualHeight * scale));
        ViewportX = (framebufferWidth - ViewportWidth) / 2;
        ViewportY = (framebufferHeight - ViewportHeight) / 2;
    }

    /// <summary>Точка окна в пикселях (Y сверху вниз) → координаты игры (виртуальные пиксели).</summary>
    public Vector2 WindowToVirtual(float x, float y)
    {
        float top = FramebufferHeight - ViewportY - ViewportHeight;
        return new Vector2(
            (x - ViewportX) * VirtualWidth / ViewportWidth,
            (y - top) * VirtualHeight / ViewportHeight);
    }
}
