using System.Numerics;
using Engine.Components;
using Engine.Scenes;

namespace Sandbox;

/// <summary>
/// Простейшая «физика» мячика: скорость, гравитация, отскок от краёв экрана.
/// (Настоящая физика на Box2D будет на этапе 5.)
/// </summary>
public sealed class Bouncer : Component
{
    public Vector2 Velocity { get; set; }

    public float Gravity { get; set; } = 900f;

    /// <summary>Какая доля скорости сохраняется при ударе о стенку.</summary>
    public float Bounciness { get; set; } = 0.8f;

    /// <summary>Радиус мячика в пикселях мира.</summary>
    public float Radius { get; set; } = 16f;

    protected override void FixedUpdate(float dt)
    {
        var velocity = Velocity + new Vector2(0f, Gravity * dt);
        var position = Transform.Position + velocity * dt;

        float minX = Radius, maxX = Scene.ScreenWidth - Radius;
        float minY = Radius, maxY = Scene.ScreenHeight - Radius;

        if (position.X < minX) { position.X = minX; velocity.X = MathF.Abs(velocity.X) * Bounciness; }
        if (position.X > maxX) { position.X = maxX; velocity.X = -MathF.Abs(velocity.X) * Bounciness; }
        if (position.Y < minY) { position.Y = minY; velocity.Y = MathF.Abs(velocity.Y) * Bounciness; }
        if (position.Y > maxY) { position.Y = maxY; velocity.Y = -MathF.Abs(velocity.Y) * Bounciness; }

        Velocity = velocity;
        Transform.Position = position;
    }
}

/// <summary>Удаляет объект через заданное время; в последнюю секунду он плавно тает.</summary>
public sealed class Lifetime : Component
{
    private SpriteRenderer? _sprite;
    private float _baseAlpha = 1f;

    public float Seconds { get; set; } = 5f;

    protected override void Start()
    {
        _sprite = GetComponent<SpriteRenderer>();
        if (_sprite is not null)
            _baseAlpha = _sprite.Color.A;
    }

    protected override void Update(float dt)
    {
        Seconds -= dt;
        if (_sprite is not null && Seconds < 1f)
            _sprite.Color = _sprite.Color.WithAlpha(_baseAlpha * MathF.Max(0f, Seconds));
        if (Seconds <= 0f)
            GameObject.Destroy();
    }
}
