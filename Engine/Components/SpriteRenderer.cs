using System.Numerics;
using Engine.Graphics;
using Engine.Scenes;

namespace Engine.Components;

/// <summary>
/// Рисует текстуру в позиции объекта с учётом его поворота и масштаба.
/// </summary>
public sealed class SpriteRenderer : Component, IRenderable
{
    public Texture? Texture { get; set; }

    /// <summary>Кусок текстуры (кадр из атласа). null — вся текстура.</summary>
    public RectInt? Source { get; set; }

    /// <summary>Тонировка и прозрачность.</summary>
    public Color Color { get; set; } = Color.White;

    /// <summary>Точка привязки: (0,0) — левый верхний угол, (0.5,0.5) — центр, (0.5,1) — низ по центру.</summary>
    public Vector2 Pivot { get; set; } = new(0.5f, 0.5f);

    public bool FlipX { get; set; }

    public bool FlipY { get; set; }

    /// <summary>Слой: меньше — ниже.</summary>
    public int Layer { get; set; }

    /// <summary>Порядок внутри слоя: меньше — ниже.</summary>
    public int Order { get; set; }

    /// <summary>Сортировать по Y (кто ниже на экране — тот ближе). Для вида сверху.</summary>
    public bool SortByY { get; set; }

    /// <summary>Рисовать в экранных координатах (интерфейс).</summary>
    public bool ScreenSpace { get; set; }

    float IRenderable.SortKey => SortByY ? Transform.WorldPosition.Y : Order;

    public void Render(SpriteBatch sprites)
    {
        if (Texture is null)
            return;

        RectInt source = Source ?? new RectInt(0, 0, Texture.Width, Texture.Height);
        var origin = new Vector2(source.Width * Pivot.X, source.Height * Pivot.Y);
        Vector2 scale = Transform.WorldScale;
        Vector2 position = Transform.WorldPosition;

        // Спрайт за краем экрана не рисуем: радиус — расстояние от точки привязки до дальнего угла.
        float reachX = MathF.Max(origin.X, source.Width - origin.X) * MathF.Abs(scale.X);
        float reachY = MathF.Max(origin.Y, source.Height - origin.Y) * MathF.Abs(scale.Y);
        if (!sprites.IsVisible(position, MathF.Sqrt(reachX * reachX + reachY * reachY)))
            return;

        if (FlipX)
            scale.X = -scale.X;
        if (FlipY)
            scale.Y = -scale.Y;

        sprites.Draw(Texture, position, source, Color, Transform.WorldRotation, origin, scale);
    }
}
