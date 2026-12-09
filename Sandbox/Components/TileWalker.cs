using System.Numerics;
using Engine.Components;
using Engine.Input;
using Engine.Scenes;

namespace Sandbox;

/// <summary>
/// Ходьба по тайловой карте: WASD/стрелки, непроходимые тайлы, анимации «стоит» и «идёт».
/// Столкновения проверяются отдельно по X и по Y — так персонаж скользит вдоль стен, а не застревает.
/// </summary>
public sealed class TileWalker : Component
{
    private SpriteRenderer? _sprite;
    private SpriteAnimator? _animator;

    public Tilemap? Map { get; set; }

    /// <summary>Номера тайлов, сквозь которые нельзя пройти.</summary>
    public HashSet<int> SolidTiles { get; } = new();

    public float Speed { get; set; } = 220f;

    /// <summary>Половина размера «ног» персонажа — коробки, которая сталкивается со стенами.</summary>
    public Vector2 HalfSize { get; set; } = new(14f, 8f);

    /// <summary>Сдвиг коробки ног от центра персонажа (вниз — к ногам).</summary>
    public Vector2 FeetOffset { get; set; } = new(0f, 14f);

    protected override void Start()
    {
        _sprite = GetComponent<SpriteRenderer>();
        _animator = GetComponent<SpriteAnimator>();
        _animator?.Play("idle");
    }

    protected override void Update(float dt)
    {
        var direction = new Vector2(
            Keyboard.Axis(Key.A, Key.D) + Keyboard.Axis(Key.Left, Key.Right),
            Keyboard.Axis(Key.W, Key.S) + Keyboard.Axis(Key.Up, Key.Down));
        if (direction.LengthSquared() > 1f)
            direction = Vector2.Normalize(direction);

        Vector2 delta = direction * Speed * dt;
        TryMove(new Vector2(delta.X, 0f));
        TryMove(new Vector2(0f, delta.Y));

        bool moving = direction != Vector2.Zero;
        _animator?.Play(moving ? "walk" : "idle");
        if (_sprite is not null && direction.X != 0f)
            _sprite.FlipX = direction.X < 0f;
    }

    private void TryMove(Vector2 delta)
    {
        if (delta == Vector2.Zero)
            return;
        Vector2 target = Transform.Position + delta;
        if (!IsBlocked(target))
            Transform.Position = target;
    }

    private bool IsBlocked(Vector2 position)
    {
        if (Map is null)
            return false;
        Vector2 feet = position + FeetOffset;
        return IsSolid(feet + new Vector2(-HalfSize.X, -HalfSize.Y))
            || IsSolid(feet + new Vector2(HalfSize.X, -HalfSize.Y))
            || IsSolid(feet + new Vector2(-HalfSize.X, HalfSize.Y))
            || IsSolid(feet + new Vector2(HalfSize.X, HalfSize.Y));
    }

    private bool IsSolid(Vector2 point)
    {
        var (x, y) = Map!.WorldToCell(point);
        return !Map.InBounds(x, y) || SolidTiles.Contains(Map.GetTile(x, y));
    }
}
