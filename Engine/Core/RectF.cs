using System.Numerics;

namespace Engine;

/// <summary>
/// Прямоугольник с дробными координатами (в мире или на экране). X, Y — левый верхний угол.
/// </summary>
public readonly record struct RectF(float X, float Y, float Width, float Height)
{
    public float Left => X;

    public float Top => Y;

    public float Right => X + Width;

    public float Bottom => Y + Height;

    public Vector2 Center => new(X + Width / 2f, Y + Height / 2f);

    public static RectF FromMinMax(Vector2 min, Vector2 max) => new(min.X, min.Y, max.X - min.X, max.Y - min.Y);

    public bool Contains(Vector2 point) =>
        point.X >= X && point.X < Right && point.Y >= Y && point.Y < Bottom;

    public bool Intersects(RectF other) =>
        X < other.Right && other.X < Right && Y < other.Bottom && other.Y < Bottom;

    /// <summary>Пересекается ли с кругом (удобно для быстрой проверки «виден ли объект»).</summary>
    public bool IntersectsCircle(Vector2 center, float radius) =>
        center.X + radius >= X && center.X - radius <= Right &&
        center.Y + radius >= Y && center.Y - radius <= Bottom;
}
