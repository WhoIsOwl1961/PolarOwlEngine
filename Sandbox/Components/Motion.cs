using System.Numerics;
using Engine.Components;
using Engine.Graphics;
using Engine.Scenes;

namespace Sandbox;

/* Вращает объект. Дети вращаются вокруг него вместе с ним. */
public sealed class Rotator : Component
{
    /* Скорость в радианах в секунду (отрицательная — против часовой). */
    public float Speed { get; set; } = 1f;

    protected override void Update(float dt) => Transform.Rotation += Speed * dt;
}

/* «Дышит»: масштаб объекта плавно колеблется вокруг базового. */
public sealed class Pulse : Component
{
    public Vector2 BaseScale { get; set; } = Vector2.One;

    /* Размах колебания: 0.15 — ±15 %. */
    public float Amount { get; set; } = 0.15f;

    public float Speed { get; set; } = 4f;

    /* Сдвиг по фазе, чтобы соседние объекты пульсировали вразнобой. */
    public float Phase { get; set; }

    protected override void Update(float dt)
    {
        float k = 1f + Amount * MathF.Sin((float)Time.TotalTime * Speed + Phase);
        Transform.Scale = BaseScale * k;
    }
}

/* Плавно переливает цвет SpriteRenderer между двумя цветами. */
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
