namespace Engine;

/// <summary>
/// Прямоугольник в целых пикселях. Например, кадр спрайта внутри атласа.
/// </summary>
public readonly record struct RectInt(int X, int Y, int Width, int Height)
{
    public int Right => X + Width;

    public int Bottom => Y + Height;
}
