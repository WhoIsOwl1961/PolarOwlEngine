using System.Numerics;
using Engine.Components;
using Engine.Graphics;
using Engine.Scenes;

namespace Sandbox;

/// <summary>Вращает объект. Дети вращаются вокруг него вместе с ним.</summary>
public sealed class Rotator : Component
{
    /// <summary>Скорость в радианах в секунду (отрицательная — против часовой).</summary>
    public float Speed { get; set; } = 1f;

    protected override void Update(float dt) => Transform.Rotation += Speed * dt;
}

/// <summary>«Дышит»: масштаб объекта плавно колеблется вокруг базового.</summary>
public sealed class Pulse : Component
{
    public Vector2 BaseScale { get; set; } = Vector2.One;

    /// <summary>Размах колебания: 0.15 — ±15 %.</summary>
    public float Amount { get; set; } = 0.15f;

    public float Speed { get; set; } = 4f;

    /// <summary>Сдвиг по фазе, чтобы соседние объекты пульсировали вразнобой.</summary>
    public float Phase { get; set; }

    protected override void Update(float dt)
    {
        float k = 1f + Amount * MathF.Sin((float)Time.TotalTime * Speed + Phase);
        Transform.Scale = BaseScale * k;
    }
}

/// <summary>Плавно переливает цвет SpriteRenderer между двумя цветами.</summary>
public sealed class ColorCycle : Component
{
    private SpriteRenderer? _sprite;

    public Color From { get; set; } = Color.Gold;

    public Color To { get; set; } = Color.Red;

    public float Speed { get; set; } = 1f;

    public float Phase { get; set; }

    protected override void Start() => _sprite = GetComponent<SpriteRenderer>();

    protected override void Update(float dt)
    {
        if (_sprite is null)
            return;
        float t = 0.5f + 0.5f * MathF.Sin((float)Time.TotalTime * Speed + Phase);
        _sprite.Color = Color.Lerp(From, To, t);
    }
}
