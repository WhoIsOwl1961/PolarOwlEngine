using System.Numerics;

namespace Engine.Graphics;

/// <summary>
/// 2D-камера. Position — точка мира в центре экрана, Zoom — приближение, Rotation — поворот в радианах.
/// Ось Y направлена вниз, как в большинстве 2D-движков.
/// </summary>
public sealed class Camera2D
{
    public Vector2 Position { get; set; }

    public float Zoom { get; set; } = 1f;

    public float Rotation { get; set; }

    /// <summary>Матрица «мир → экранные пиксели».</summary>
    public Matrix3x2 GetViewMatrix(int screenWidth, int screenHeight) =>
        Matrix3x2.CreateTranslation(-Position) *
        Matrix3x2.CreateRotation(-Rotation) *
        Matrix3x2.CreateScale(Zoom) *
        Matrix3x2.CreateTranslation(screenWidth / 2f, screenHeight / 2f);

    /// <summary>Перевести точку экрана (например, курсор) в координаты мира.</summary>
    public Vector2 ScreenToWorld(Vector2 screenPoint, int screenWidth, int screenHeight)
    {
        Matrix3x2.Invert(GetViewMatrix(screenWidth, screenHeight), out var inverse);
        return Vector2.Transform(screenPoint, inverse);
    }

    /// <summary>Перевести точку мира в координаты экрана.</summary>
    public Vector2 WorldToScreen(Vector2 worldPoint, int screenWidth, int screenHeight) =>
        Vector2.Transform(worldPoint, GetViewMatrix(screenWidth, screenHeight));
}
