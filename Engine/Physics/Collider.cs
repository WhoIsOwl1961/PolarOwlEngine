using System.Numerics;
using Brutal.Box2DApi;
using Engine.Components;
using Engine.Graphics;
using Engine.Scenes;

namespace Engine.Physics;

/*
 * Форма объекта для столкновений. Без Rigidbody на том же объекте коллайдер неподвижный (стена, пол).
 * С Rigidbody — форма тела (можно несколько коллайдеров на одном объекте).
 * Размеры в пикселях; масштаб объекта (Transform.Scale) учитывается при создании.
 * Изменил размер или масштаб после создания — вызови Refresh().
 */
public abstract class Collider : Component
{
    private bool _isTrigger;
    private float _friction = 0.6f;
    private float _bounciness;
    private float _density = 1f;
    private Vector2 _offset;
    private int _collisionLayer;
    private ulong _collisionMask = ulong.MaxValue;

    internal PhysicsWorld? World;
    internal B2Shape Shape;
    internal B2Body OwnBody; // своё статическое тело, если на объекте нет Rigidbody
    internal Rigidbody? AttachedBody;
    internal int ListIndex = -1;
    // С какими положением и масштабом построена форма: изменились (редактор, код) — перестраиваем.
    internal Vector2 BuiltScale;
    internal Vector2 BuiltPosition;
    internal float BuiltRotation;

    /* Rigidbody, к которому прикреплён коллайдер (null — неподвижный коллайдер). */
    public Rigidbody? Rigidbody => AttachedBody;

    /* Форма создана. */
    public bool HasShape => World is not null && !Shape.IsNull();

    /*
     * Триггер: ничего не толкает, только сообщает OnTriggerEnter / OnTriggerExit
     * (зона, монетка, чекпоинт). Срабатывает на тела с Rigidbody.
     */
    public bool IsTrigger
    {
        get => _isTrigger;
        set
        {
            if (_isTrigger == value)
                return;
            _isTrigger = value;
            Refresh();
        }
    }

    /* Трение 0..1+: 0 — лёд, 0.6 — обычное, 1 — резина. */
    public float Friction
    {
        get => _friction;
        set
        {
            _friction = value;
            if (HasShape)
                Shape.SetFriction(value);
        }
    }

    /* Упругость 0..1: 0 — не отскакивает, 1 — отскакивает без потерь. */
    public float Bounciness
    {
        get => _bounciness;
        set
        {
            _bounciness = value;
            if (HasShape)
                Shape.SetRestitution(value);
        }
    }

    /* Плотность: масса = плотность × площадь (в метрах, 100 px = 1 м). По умолчанию 1. */
    public float Density
    {
        get => _density;
        set
        {
            _density = value;
            if (HasShape)
                Shape.SetDensity(value, true);
        }
    }

    /* Сдвиг формы от центра объекта в пикселях. */
    public Vector2 Offset
    {
        get => _offset;
        set
        {
            if (_offset == value)
                return;
            _offset = value;
            Refresh();
        }
    }

    /* Слой столкновений 0..63 (например, 0 — мир, 1 — игрок, 2 — враги, 3 — пули). */
    public int CollisionLayer
    {
        get => _collisionLayer;
        set
        {
            _collisionLayer = Math.Clamp(value, 0, 63);
            ApplyFilter();
        }
    }

    /*
     * С какими слоями сталкивается: битовая маска. По умолчанию — со всеми.
     * Пример: пули не задевают друг друга — CollisionMask = PhysicsWorld.AllLayersExcept(3).
     * Столкновение есть, только если оба коллайдера «согласны».
     */
    public ulong CollisionMask
    {
        get => _collisionMask;
        set
        {
            _collisionMask = value;
            ApplyFilter();
        }
    }

    /* Пересоздать форму (после изменения размера, сдвига или масштаба объекта). */
    public void Refresh() => World?.RebuildCollider(this);

    protected internal override void Awake() => Scene.Physics.AddCollider(this);

    protected internal override void OnDestroy() => World?.RemoveCollider(this);

    internal B2ShapeDef CreateDefinition()
    {
        var def = new B2ShapeDef();
        def.Density = _density;
        def.Material.Friction = _friction;
        def.Material.Restitution = _bounciness;
        def.Filter = CreateFilter();
        def.IsSensor = _isTrigger;
        def.EnableSensorEvents = true;
        def.EnableContactEvents = true;
        def.EnableHitEvents = !_isTrigger;
        return def;
    }

    /* Создать форму Box2D на теле. scale — масштаб объекта в мире. */
    internal abstract B2Shape CreateShape(B2Body body, in B2ShapeDef def, Vector2 scale);

    /* Нарисовать форму для отладки (в координатах мира). */
    internal abstract void DrawDebug(SpriteBatch sprites, Texture circle, Vector2 position, float rotation, Vector2 scale, Color color);

    /* Размер спрайта объекта (если есть) — для коллайдеров «по картинке». */
    internal bool TryGetSpriteSize(out Vector2 size, out Vector2 pivot)
    {
        var sprite = GameObject.GetComponent<SpriteRenderer>();
        if (sprite?.Texture is { } texture)
        {
            size = sprite.Source is { } source
                ? new Vector2(source.Width, source.Height)
                : new Vector2(texture.Width, texture.Height);
            pivot = sprite.Pivot;
            return true;
        }
        size = Vector2.Zero;
        pivot = new Vector2(0.5f);
        return false;
    }

    private B2Filter CreateFilter()
    {
        var filter = new B2Filter();
        filter.CategoryBits = 1UL << _collisionLayer;
        filter.MaskBits = _collisionMask;
        filter.GroupIndex = 0;
        return filter;
    }

    private void ApplyFilter()
    {
        if (HasShape)
            Shape.SetFilter(CreateFilter());
    }

    internal static Vector2 Rotate(Vector2 v, float angle)
    {
        var (sin, cos) = MathF.SinCos(angle);
        return new Vector2(v.X * cos - v.Y * sin, v.X * sin + v.Y * cos);
    }
}

/*
 * Прямоугольный коллайдер. Size = 0 — по размеру спрайта объекта.
 * CornerRadius скругляет углы (персонаж не цепляется за стыки плиток).
 */
public sealed class BoxCollider : Collider
{
    private Vector2 _size;
    private float _cornerRadius;

    /* Размер в пикселях (до масштаба объекта). 0 — по спрайту. */
    public Vector2 Size
    {
        get => _size;
        set
        {
            if (_size == value)
                return;
            _size = value;
            Refresh();
        }
    }

    /* Радиус скругления углов в пикселях. */
    public float CornerRadius
    {
        get => _cornerRadius;
        set
        {
            if (_cornerRadius == value)
                return;
            _cornerRadius = value;
            Refresh();
        }
    }

    internal override B2Shape CreateShape(B2Body body, in B2ShapeDef def, Vector2 scale)
    {
        GetGeometry(scale, out Vector2 size, out Vector2 center);
        float halfWidth = MathF.Max(size.X / 2f, 0.5f);
        float halfHeight = MathF.Max(size.Y / 2f, 0.5f);
        float radius = Math.Clamp(_cornerRadius * MathF.Min(scale.X, scale.Y), 0f, MathF.Min(halfWidth, halfHeight) * 0.9f);
        float ppm = PhysicsWorld.PixelsPerMeter;

        B2Polygon polygon = radius > 0f
            ? Box2D.MakeOffsetRoundedBox((halfWidth - radius) / ppm, (halfHeight - radius) / ppm,
                PhysicsWorld.ToMeters(center), PhysicsWorld.IdentityRot, radius / ppm)
            : Box2D.MakeOffsetBox(halfWidth / ppm, halfHeight / ppm, PhysicsWorld.ToMeters(center), PhysicsWorld.IdentityRot);
        return body.CreatePolygonShape(in def, in polygon);
    }

    internal override void DrawDebug(SpriteBatch sprites, Texture circle, Vector2 position, float rotation, Vector2 scale, Color color)
    {
        GetGeometry(scale, out Vector2 size, out Vector2 center);
        Vector2 worldCenter = position + Rotate(center, rotation);
        sprites.Draw(sprites.Pixel, worldCenter, null, color, rotation, new Vector2(0.5f), size);
    }

    private void GetGeometry(Vector2 scale, out Vector2 size, out Vector2 center)
    {
        Vector2 baseSize = _size;
        Vector2 pivotShift = Vector2.Zero;
        if (baseSize.X <= 0f || baseSize.Y <= 0f)
        {
            if (TryGetSpriteSize(out Vector2 spriteSize, out Vector2 pivot))
            {
                if (baseSize.X <= 0f)
                    baseSize.X = spriteSize.X;
                if (baseSize.Y <= 0f)
                    baseSize.Y = spriteSize.Y;
                // Спрайт с опорной точкой не в центре: коробка встаёт по картинке.
                pivotShift = (new Vector2(0.5f) - pivot) * spriteSize;
            }
            else
            {
                if (baseSize.X <= 0f)
                    baseSize.X = 32f;
                if (baseSize.Y <= 0f)
                    baseSize.Y = 32f;
            }
        }
        size = baseSize * scale;
        center = (Offset + pivotShift) * scale;
    }
}

/* Круглый коллайдер. Radius = 0 — по спрайту (половина большей стороны). */
public sealed class CircleCollider : Collider
{
    private float _radius;

    /* Радиус в пикселях (до масштаба объекта). 0 — по спрайту. */
    public float Radius
    {
        get => _radius;
        set
        {
            if (_radius == value)
                return;
            _radius = value;
            Refresh();
        }
    }

    internal override B2Shape CreateShape(B2Body body, in B2ShapeDef def, Vector2 scale)
    {
        GetGeometry(scale, out float radius, out Vector2 center);
        var circle = new B2Circle
        {
            Center = PhysicsWorld.ToMeters(center),
            Radius = MathF.Max(radius, 0.5f) / PhysicsWorld.PixelsPerMeter,
        };
        return body.CreateCircleShape(in def, in circle);
    }

    internal override void DrawDebug(SpriteBatch sprites, Texture circle, Vector2 position, float rotation, Vector2 scale, Color color)
    {
        GetGeometry(scale, out float radius, out Vector2 center);
        Vector2 worldCenter = position + Rotate(center, rotation);
        float textureScale = radius * 2f / circle.Width;
        sprites.Draw(circle, worldCenter, null, color, 0f, new Vector2(circle.Width / 2f, circle.Height / 2f), new Vector2(textureScale));
    }

    private void GetGeometry(Vector2 scale, out float radius, out Vector2 center)
    {
        float baseRadius = _radius;
        Vector2 pivotShift = Vector2.Zero;
        if (baseRadius <= 0f)
        {
            if (TryGetSpriteSize(out Vector2 spriteSize, out Vector2 pivot))
            {
                baseRadius = MathF.Max(spriteSize.X, spriteSize.Y) / 2f;
                pivotShift = (new Vector2(0.5f) - pivot) * spriteSize;
            }
            else
            {
                baseRadius = 16f;
            }
        }
        radius = baseRadius * MathF.Max(scale.X, scale.Y);
        center = (Offset + pivotShift) * scale;
    }
}

/*
 * Отрезок: тонкая линия-стена (пол уровня, наклонная горка). Не имеет массы —
 * используй без Rigidbody или с кинематическим телом.
 */
public sealed class EdgeCollider : Collider
{
    private Vector2 _start = new(-50f, 0f);
    private Vector2 _end = new(50f, 0f);

    /* Начало отрезка относительно объекта, в пикселях. */
    public Vector2 PointA
    {
        get => _start;
        set
        {
            _start = value;
            Refresh();
        }
    }

    /* Конец отрезка относительно объекта, в пикселях. */
    public Vector2 PointB
    {
        get => _end;
        set
        {
            _end = value;
            Refresh();
        }
    }

    internal override B2Shape CreateShape(B2Body body, in B2ShapeDef def, Vector2 scale)
    {
        var segment = new B2Segment
        {
            Point1 = PhysicsWorld.ToMeters((Offset + _start) * scale),
            Point2 = PhysicsWorld.ToMeters((Offset + _end) * scale),
        };
        return body.CreateSegmentShape(in def, in segment);
    }

    internal override void DrawDebug(SpriteBatch sprites, Texture circle, Vector2 position, float rotation, Vector2 scale, Color color)
    {
        Vector2 a = position + Rotate((Offset + _start) * scale, rotation);
        Vector2 b = position + Rotate((Offset + _end) * scale, rotation);
        Vector2 delta = b - a;
        float length = delta.Length();
        if (length < 0.01f)
            return;
        sprites.Draw(sprites.Pixel, a, null, color, MathF.Atan2(delta.Y, delta.X), new Vector2(0f, 0.5f), new Vector2(length, 3f));
    }
}
