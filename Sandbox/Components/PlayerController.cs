using System.Numerics;
using Engine.Components;
using Engine.Input;
using Engine.Scenes;

namespace Sandbox;

/// <summary>
/// Управление персонажем: WASD/стрелки, Shift — бег (тратит выносливость).
/// </summary>
public sealed class PlayerController : Component
{
    private SpriteRenderer? _sprite;

    public float WalkSpeed { get; set; } = 260f;

    public float SprintSpeed { get; set; } = 480f;

    /// <summary>Персонаж не уходит дальше этого расстояния от центра по X и Y.</summary>
    public float Limit { get; set; } = 768f;

    /// <summary>Выносливость от 0 до 1.</summary>
    public float Stamina { get; private set; } = 1f;

    protected override void Start() => _sprite = GetComponent<SpriteRenderer>();

    protected override void Update(float dt)
    {
        var direction = new Vector2(
            Keyboard.Axis(Key.A, Key.D) + Keyboard.Axis(Key.Left, Key.Right),
            Keyboard.Axis(Key.W, Key.S) + Keyboard.Axis(Key.Up, Key.Down));
        if (direction.LengthSquared() > 1f)
            direction = Vector2.Normalize(direction);

        bool moving = direction != Vector2.Zero;
        bool sprinting = moving && Keyboard.IsDown(Key.LeftShift) && Stamina > 0f;
        Stamina = sprinting
            ? MathF.Max(0f, Stamina - dt * 0.5f)
            : MathF.Min(1f, Stamina + dt * 0.25f);

        var position = Transform.Position + direction * (sprinting ? SprintSpeed : WalkSpeed) * dt;
        Transform.Position = Vector2.Clamp(position, new Vector2(-Limit), new Vector2(Limit));

        // Разворачиваем только картинку: дочерние объекты (тень, спутник) не отражаются.
        if (_sprite is not null && direction.X != 0f)
            _sprite.FlipX = direction.X < 0f;
    }
}
