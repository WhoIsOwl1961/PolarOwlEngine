using System.Numerics;
using Engine.Scenes;

namespace Engine.Components;

/// <summary>
/// Камера сцены плавно следует за целью. Работает в LateUpdate — после того, как все объекты подвинулись.
/// Bounds не даёт камере показать то, что за краем уровня.
/// </summary>
public sealed class CameraFollow : Component
{
    /// <summary>За кем следить. null — за объектом, на котором висит компонент.</summary>
    public Transform? Target { get; set; }

    /// <summary>Плавность: больше — быстрее догоняет. 0 — мгновенно.</summary>
    public float Smoothing { get; set; } = 8f;

    /// <summary>Смещение камеры относительно цели.</summary>
    public Vector2 Offset { get; set; }

    /// <summary>Границы уровня в мире. Камера не покажет ничего за ними. null — без ограничений.</summary>
    public RectF? Bounds { get; set; }

    protected internal override void Start() => Scene.Camera.Position = Clamp(TargetPosition);

    protected internal override void LateUpdate(float dt)
    {
        var camera = Scene.Camera;
        var position = Smoothing <= 0f
            ? TargetPosition
            : Vector2.Lerp(camera.Position, TargetPosition, 1f - MathF.Exp(-Smoothing * dt));
        camera.Position = Clamp(position);
    }

    private Vector2 TargetPosition => (Target ?? Transform).WorldPosition + Offset;

    private Vector2 Clamp(Vector2 position)
    {
        if (Bounds is not { } bounds)
            return position;

        // Половина видимой области в мире (с учётом зума).
        float zoom = MathF.Max(Scene.Camera.Zoom, 0.0001f);
        float halfWidth = Scene.ScreenWidth / 2f / zoom;
        float halfHeight = Scene.ScreenHeight / 2f / zoom;

        float x = bounds.Width <= halfWidth * 2f
            ? bounds.Center.X
            : Math.Clamp(position.X, bounds.Left + halfWidth, bounds.Right - halfWidth);
        float y = bounds.Height <= halfHeight * 2f
            ? bounds.Center.Y
            : Math.Clamp(position.Y, bounds.Top + halfHeight, bounds.Bottom - halfHeight);
        return new Vector2(x, y);
    }
}
