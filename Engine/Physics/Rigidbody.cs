using System.Numerics;
using Brutal.Box2DApi;
using Engine.Scenes;

namespace Engine.Physics;

/*
 * Физическое тело: объект падает, сталкивается, толкается (Box2D).
 * Добавь к объекту Rigidbody и коллайдер (BoxCollider, CircleCollider):
 *   ball.AddComponent(new Rigidbody());
 *   ball.AddComponent(new CircleCollider { Radius = 16, Bounciness = 0.6f });
 * Все величины — в пикселях и секундах (скорость в пикс/с, сила в пикселях), углы — в радианах.
 * Тело должно быть корневым объектом (без родителя), иначе родитель будет «перетаскивать» его.
 */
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

    /* Тело создано и живо. */
    public bool HasBody => World is not null && !Body.IsNull();

    /* Динамическое, кинематическое или статическое. */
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

    /* Множитель гравитации: 0 — невесомость, 2 — падает вдвое быстрее. */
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

    /* Сопротивление движению (как воздух или вода). 0 — нет. */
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

    /* Сопротивление вращению. 0 — нет. */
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

    /* Не вращаться от ударов (персонаж в платформере). */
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

    /* Быстрое тело (пуля): точнее проверяет столкновения, чтобы не пролетать сквозь стены. */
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

    /*
     * Плавность: между шагами физики (60 в секунду) положение рисуется с промежуточными значениями,
     * поэтому движение не дёргается при 100+ FPS. Выключи, если нужна точная позиция в Transform.
     */
    public bool Interpolate { get; set; } = true;

    /* Скорость в пикселях в секунду. */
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

    /* Скорость вращения в радианах в секунду (положительная — по часовой стрелке). */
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

    /* Точное положение тела по физике (Transform может отставать на долю кадра из-за плавности). */
    public Vector2 Position => HasBody ? PhysicsWorld.ToPixels(Body.GetPosition()) : Transform.WorldPosition;

    /* Точный угол тела по физике. */
    public float Rotation => HasBody ? PhysicsWorld.GetAngle(Body.GetRotation()) : Transform.WorldRotation;

    /* Масса в килограммах: считается из коллайдеров (плотность × площадь). */
    public float Mass => HasBody ? Body.GetMass() : 0f;

    /* Тело «уснуло» (лежит неподвижно и не считается — так физика экономит время). */
    public bool IsSleeping => HasBody && !Body.IsAwake();

    /* Разбудить тело (например, после того как убрали опору из-под него). */
    public void WakeUp()
    {
        if (HasBody)
            Body.SetAwake(true);
    }

    /* Сила к центру масс (действует, пока вызываешь, — вызывай в FixedUpdate). */
    public void AddForce(Vector2 force)
    {
        if (HasBody)
            Body.ApplyForceToCenter(PhysicsWorld.ToMeters(force), true);
    }

    /* Сила в точке мира: тело ещё и закрутится. */
    public void AddForceAtPoint(Vector2 force, Vector2 worldPoint)
    {
        if (HasBody)
            Body.ApplyForce(PhysicsWorld.ToMeters(force), PhysicsWorld.ToMeters(worldPoint), true);
    }

    /* Мгновенный толчок (прыжок, взрыв): меняет скорость на impulse / масса. */
    public void AddImpulse(Vector2 impulse)
    {
        if (HasBody)
            Body.ApplyLinearImpulseToCenter(PhysicsWorld.ToMeters(impulse), true);
    }

    /* Крутящий момент (вызывай в FixedUpdate). */
    public void AddTorque(float torque)
    {
        if (HasBody)
            Body.ApplyTorque(torque / (PhysicsWorld.PixelsPerMeter * PhysicsWorld.PixelsPerMeter), true);
    }

    /* Мгновенный закручивающий толчок. */
    public void AddAngularImpulse(float impulse)
    {
        if (HasBody)
            Body.ApplyAngularImpulse(impulse / (PhysicsWorld.PixelsPerMeter * PhysicsWorld.PixelsPerMeter), true);
    }

    /*
     * Плавно привести кинематическое тело в точку за один шаг физики (лифт, движущаяся платформа).
     * В отличие от телепорта, тело толкает тех, кто на нём стоит. Вызывай в FixedUpdate.
     */
    public void MovePosition(Vector2 position, float? rotation = null)
    {
        HasMoveTarget = true;
        MoveTargetPosition = position;
        MoveTargetRotation = rotation ?? (HasBody ? PhysicsWorld.GetAngle(Body.GetRotation()) : Transform.WorldRotation);
    }

    /* Мгновенно переставить тело (скорость сохраняется). То же, что записать Transform.Position. */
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
