using System.Numerics;
using Brutal.Box2DApi;
using Engine.Scenes;

namespace Engine.Physics;

/// <summary>
/// Физическое тело: объект падает, сталкивается, толкается (Box2D).
/// Добавь к объекту Rigidbody и коллайдер (BoxCollider, CircleCollider):
///   ball.AddComponent(new Rigidbody());
///   ball.AddComponent(new CircleCollider { Radius = 16, Bounciness = 0.6f });
/// Все величины — в пикселях и секундах (скорость в пикс/с, сила в пикселях), углы — в радианах.
/// Тело должно быть корневым объектом (без родителя), иначе родитель будет «перетаскивать» его.
/// </summary>
public sealed class Rigidbody : Component
{
    private BodyType _type = BodyType.Dynamic;
    private float _gravityScale = 1f;
    private float _linearDamping;
    private float _angularDamping;
    private bool _fixedRotation;
    private bool _isBullet;
    private Vector2 _initialVelocity;
    private float _initialAngularVelocity;

    internal PhysicsWorld? World;
    internal B2Body Body;
    internal int Id = -1;
    internal bool BodyEnabled = true;

    // Состояние для плавности: где тело было до шага физики и где после.
    internal Vector2 PreviousPosition;
    internal float PreviousRotation;
    internal Vector2 CurrentPosition;
    internal float CurrentRotation;
    internal Vector2 WrittenPosition;
    internal float WrittenRotation;
    internal bool MovedLastStep;
    internal bool HasMoveTarget;
    internal Vector2 MoveTargetPosition;
    internal float MoveTargetRotation;

    /// <summary>Тело создано и живо.</summary>
    public bool HasBody => World is not null && !Body.IsNull();

    /// <summary>Динамическое, кинематическое или статическое.</summary>
    public BodyType Type
    {
        get => _type;
        set
        {
            if (_type == value)
                return;
            _type = value;
            if (HasBody)
                Body.SetType(PhysicsWorld.ToBox2D(value));
        }
    }

    /// <summary>Множитель гравитации: 0 — невесомость, 2 — падает вдвое быстрее.</summary>
    public float GravityScale
    {
        get => _gravityScale;
        set
        {
            _gravityScale = value;
            if (HasBody)
                Body.SetGravityScale(value);
        }
    }

    /// <summary>Сопротивление движению (как воздух или вода). 0 — нет.</summary>
    public float LinearDamping
    {
        get => _linearDamping;
        set
        {
            _linearDamping = value;
            if (HasBody)
                Body.SetLinearDamping(value);
        }
    }

    /// <summary>Сопротивление вращению. 0 — нет.</summary>
    public float AngularDamping
    {
        get => _angularDamping;
        set
        {
            _angularDamping = value;
            if (HasBody)
                Body.SetAngularDamping(value);
        }
    }

    /// <summary>Не вращаться от ударов (персонаж в платформере).</summary>
    public bool FixedRotation
    {
        get => _fixedRotation;
        set
        {
            _fixedRotation = value;
            if (HasBody)
                Body.SetFixedRotation(value);
        }
    }

    /// <summary>Быстрое тело (пуля): точнее проверяет столкновения, чтобы не пролетать сквозь стены.</summary>
    public bool IsBullet
    {
        get => _isBullet;
        set
        {
            _isBullet = value;
            if (HasBody)
                Body.SetBullet(value);
        }
    }

    /// <summary>
    /// Плавность: между шагами физики (60 в секунду) положение рисуется с промежуточными значениями,
    /// поэтому движение не дёргается при 100+ FPS. Выключи, если нужна точная позиция в Transform.
    /// </summary>
    public bool Interpolate { get; set; } = true;

    /// <summary>Скорость в пикселях в секунду.</summary>
    public Vector2 Velocity
    {
        get => HasBody ? PhysicsWorld.ToPixels(Body.GetLinearVelocity()) : _initialVelocity;
        set
        {
            if (HasBody)
                Body.SetLinearVelocity(PhysicsWorld.ToMeters(value));
            else
                _initialVelocity = value;
        }
    }

    /// <summary>Скорость вращения в радианах в секунду (положительная — по часовой стрелке).</summary>
    public float AngularVelocity
    {
        get => HasBody ? Body.GetAngularVelocity() : _initialAngularVelocity;
        set
        {
            if (HasBody)
                Body.SetAngularVelocity(value);
            else
                _initialAngularVelocity = value;
        }
    }

    /// <summary>Точное положение тела по физике (Transform может отставать на долю кадра из-за плавности).</summary>
    public Vector2 Position => HasBody ? PhysicsWorld.ToPixels(Body.GetPosition()) : Transform.WorldPosition;

    /// <summary>Точный угол тела по физике.</summary>
    public float Rotation => HasBody ? PhysicsWorld.GetAngle(Body.GetRotation()) : Transform.WorldRotation;

    /// <summary>Масса в килограммах: считается из коллайдеров (плотность × площадь).</summary>
    public float Mass => HasBody ? Body.GetMass() : 0f;

    /// <summary>Тело «уснуло» (лежит неподвижно и не считается — так физика экономит время).</summary>
    public bool IsSleeping => HasBody && !Body.IsAwake();

    /// <summary>Разбудить тело (например, после того как убрали опору из-под него).</summary>
    public void WakeUp()
    {
        if (HasBody)
            Body.SetAwake(true);
    }

    /// <summary>Сила к центру масс (действует, пока вызываешь, — вызывай в FixedUpdate).</summary>
    public void AddForce(Vector2 force)
    {
        if (HasBody)
            Body.ApplyForceToCenter(PhysicsWorld.ToMeters(force), true);
    }

    /// <summary>Сила в точке мира: тело ещё и закрутится.</summary>
    public void AddForceAtPoint(Vector2 force, Vector2 worldPoint)
    {
        if (HasBody)
            Body.ApplyForce(PhysicsWorld.ToMeters(force), PhysicsWorld.ToMeters(worldPoint), true);
    }

    /// <summary>Мгновенный толчок (прыжок, взрыв): меняет скорость на impulse / масса.</summary>
    public void AddImpulse(Vector2 impulse)
    {
        if (HasBody)
            Body.ApplyLinearImpulseToCenter(PhysicsWorld.ToMeters(impulse), true);
    }

    /// <summary>Крутящий момент (вызывай в FixedUpdate).</summary>
    public void AddTorque(float torque)
    {
        if (HasBody)
            Body.ApplyTorque(torque / (PhysicsWorld.PixelsPerMeter * PhysicsWorld.PixelsPerMeter), true);
    }

    /// <summary>Мгновенный закручивающий толчок.</summary>
    public void AddAngularImpulse(float impulse)
    {
        if (HasBody)
            Body.ApplyAngularImpulse(impulse / (PhysicsWorld.PixelsPerMeter * PhysicsWorld.PixelsPerMeter), true);
    }

    /// <summary>
    /// Плавно привести кинематическое тело в точку за один шаг физики (лифт, движущаяся платформа).
    /// В отличие от телепорта, тело толкает тех, кто на нём стоит. Вызывай в FixedUpdate.
    /// </summary>
    public void MovePosition(Vector2 position, float? rotation = null)
    {
        HasMoveTarget = true;
        MoveTargetPosition = position;
        MoveTargetRotation = rotation ?? (HasBody ? PhysicsWorld.GetAngle(Body.GetRotation()) : Transform.WorldRotation);
    }

    /// <summary>Мгновенно переставить тело (скорость сохраняется). То же, что записать Transform.Position.</summary>
    public void Teleport(Vector2 position, float? rotation = null)
    {
        Transform.WorldPosition = position;
        if (rotation is { } angle)
            Transform.WorldRotation = angle;
        World?.SyncFromTransform(this);
    }

    protected internal override void Awake() => Scene.Physics.AddRigidbody(this);

    protected internal override void OnDestroy() => World?.RemoveRigidbody(this);

    internal unsafe B2BodyDef CreateDefinition(Vector2 position, float rotation)
    {
        var def = new B2BodyDef();
        def.Type = PhysicsWorld.ToBox2D(_type);
        def.Position = PhysicsWorld.ToMeters(position);
        def.Rotation = PhysicsWorld.MakeRot(rotation);
        def.LinearVelocity = PhysicsWorld.ToMeters(_initialVelocity);
        def.AngularVelocity = _initialAngularVelocity;
        def.LinearDamping = _linearDamping;
        def.AngularDamping = _angularDamping;
        def.GravityScale = _gravityScale;
        def.FixedRotation = _fixedRotation;
        def.IsBullet = _isBullet;
        def.UserData = (void*)(nint)Id;
        return def;
    }
}
