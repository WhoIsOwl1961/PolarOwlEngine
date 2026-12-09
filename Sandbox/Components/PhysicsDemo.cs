using System.Numerics;
using Engine;
using Engine.Components;
using Engine.Graphics;
using Engine.Physics;
using Engine.Scenes;

namespace Sandbox;

/// <summary>Звук удара: громкость зависит от силы столкновения, панорама — от положения на экране.</summary>
public sealed class ImpactSound : Component
{
    // Общий ограничитель: когда падает гора ящиков, не больше нескольких звуков за раз.
    private static double s_windowStart;
    private static int s_inWindow;

    /// <summary>Высота звука: маленьким предметам — повыше.</summary>
    public float Pitch { get; set; } = 1f;

    protected override void OnCollisionEnter(Collision collision)
    {
        float speed = collision.ImpactSpeed;
        if (speed < 120f)
            return;

        double now = Time.TotalTime;
        if (now - s_windowStart > 0.06)
        {
            s_windowStart = now;
            s_inWindow = 0;
        }
        if (++s_inWindow > 4)
            return;

        float volume = Math.Clamp((speed - 120f) / 900f, 0.08f, 0.9f);
        float pan = Math.Clamp(Transform.WorldPosition.X / Scene.ScreenWidth * 2f - 1f, -1f, 1f) * 0.8f;
        float pitch = Pitch * (0.9f + Random.Shared.NextSingle() * 0.2f);
        Game.Audio.Play(SandboxAssets.Hit, volume, pitch, pan);
    }
}

/// <summary>
/// Зона-триггер: считает тела внутри, перекрашивает их в золотой и звенит монеткой.
/// Коллайдер зоны — IsTrigger = true: тела проходят сквозь него.
/// </summary>
public sealed class TriggerZone : Component, IRenderable
{
    private readonly Dictionary<GameObject, Color> _inside = new();

    public Vector2 Size { get; set; } = new(200f, 160f);

    public Color Tint { get; set; } = Color.Gold;

    public int Count => _inside.Count;

    public int Layer => 5;

    public float SortKey => 0f;

    public bool ScreenSpace => false;

    protected override void OnTriggerEnter(Collider other)
    {
        var visitor = other.GameObject;
        if (visitor.IsDestroyed || _inside.ContainsKey(visitor))
            return;
        var sprite = visitor.GetComponent<SpriteRenderer>();
        _inside[visitor] = sprite?.Color ?? Color.White;
        if (sprite is not null)
            sprite.Color = Tint;
        Game.Audio.Play(SandboxAssets.Coin, 0.35f, 1f + _inside.Count * 0.02f);
    }

    protected override void OnTriggerExit(Collider other)
    {
        var visitor = other.GameObject;
        if (!_inside.Remove(visitor, out var color))
            return;
        if (!visitor.IsDestroyed && visitor.GetComponent<SpriteRenderer>() is { } sprite)
            sprite.Color = color;
    }

    public void Render(SpriteBatch sprites)
    {
        var center = Transform.WorldPosition;
        var corner = center - Size / 2f;
        sprites.DrawRect(corner, Size, new Color(1f, 0.4f, 0.85f, 0.12f));
        // Рамка из четырёх полосок.
        var border = new Color(1f, 0.45f, 0.9f, 0.6f);
        sprites.DrawRect(corner, new Vector2(Size.X, 2f), border);
        sprites.DrawRect(corner + new Vector2(0f, Size.Y - 2f), new Vector2(Size.X, 2f), border);
        sprites.DrawRect(corner, new Vector2(2f, Size.Y), border);
        sprites.DrawRect(corner + new Vector2(Size.X - 2f, 0f), new Vector2(2f, Size.Y), border);
        var font = Game.Content.DefaultFont;
        sprites.DrawString(font, $"Триггер: внутри {Count}", corner + new Vector2(8f, 6f), Color.White);
    }
}

/// <summary>Кинематическая платформа: ездит туда-сюда и везёт то, что на ней лежит.</summary>
public sealed class MovingPlatform : Component
{
    private Rigidbody? _body;
    private float _time;

    public Vector2 From { get; set; }

    public Vector2 To { get; set; }

    /// <summary>Время полного круга туда и обратно, в секундах.</summary>
    public float Period { get; set; } = 5f;

    protected override void Start() => _body = GetComponent<Rigidbody>();

    protected override void FixedUpdate(float dt)
    {
        if (_body is null)
            return;
        _time += dt;
        float k = (1f - MathF.Cos(_time / Period * MathF.Tau)) / 2f; // плавно разгоняется и тормозит
        _body.MovePosition(Vector2.Lerp(From, To, k));
    }
}

/// <summary>Лазер: луч (Physics.Raycast) из точки к курсору — останавливается на первом препятствии.</summary>
public sealed class Laser : Component, IRenderable
{
    private Vector2 _end;
    private bool _hit;
    private Vector2 _normal;

    public bool Visible { get; set; } = true;

    public int Layer => 10;

    public float SortKey => 0f;

    public bool ScreenSpace => false;

    protected override void Update(float dt)
    {
        if (!Visible)
            return;
        Vector2 origin = Transform.WorldPosition;
        Vector2 target = Mouse.GetWorldPosition(Scene.Camera);
        Vector2 direction = target - origin;
        if (direction.LengthSquared() < 1f)
            direction = Vector2.UnitY;

        // Луч длиной 2000 пикселей в сторону курсора.
        _hit = Scene.Physics.Raycast(origin, direction, 2000f, out RaycastHit hit);
        _end = _hit ? hit.Point : origin + Vector2.Normalize(direction) * 2000f;
        _normal = _hit ? hit.Normal : Vector2.Zero;
    }

    public void Render(SpriteBatch sprites)
    {
        if (!Visible)
            return;
        Vector2 origin = Transform.WorldPosition;
        DrawLine(sprites, origin, _end, new Color(1f, 0.25f, 0.2f, 0.85f), 3f);
        sprites.Draw(SandboxAssets.Circle, origin, new Color(1f, 0.3f, 0.25f), 0f, new Vector2(16f), 0.5f);
        if (_hit)
        {
            sprites.Draw(SandboxAssets.Circle, _end, new Color(1f, 0.9f, 0.4f), 0f, new Vector2(16f), 0.4f);
            DrawLine(sprites, _end, _end + _normal * 30f, new Color(1f, 0.9f, 0.4f, 0.8f), 2f);
        }
    }

    private static void DrawLine(SpriteBatch sprites, Vector2 a, Vector2 b, Color color, float width)
    {
        Vector2 delta = b - a;
        float length = delta.Length();
        if (length < 0.5f)
            return;
        sprites.Draw(sprites.Pixel, a, null, color, MathF.Atan2(delta.Y, delta.X), new Vector2(0f, 0.5f), new Vector2(length, width));
    }
}
