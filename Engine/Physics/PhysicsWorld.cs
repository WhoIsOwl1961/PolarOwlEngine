using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Runtime.CompilerServices;
using Brutal;
using Brutal.Box2DApi;
using Engine.Graphics;
using float2 = Brutal.Numerics.float2; // не весь Brutal.Numerics: там есть свой Color
using Engine.Scenes;

namespace Engine.Physics;

/// <summary>
/// Физический мир сцены (Box2D): Scene.Physics. Создаётся сам при первом Rigidbody или коллайдере.
/// Шаг физики — после FixedUpdate компонентов, 60 раз в секунду (GameConfig.FixedStep).
/// Всё в пикселях: внутри Box2D считает в метрах, 1 м = PixelsPerMeter пикселей.
/// Ось Y направлена вниз, поэтому гравитация по умолчанию (0, 980) — вниз.
/// </summary>
public sealed class PhysicsWorld : IDisposable
{
    /// <summary>Пикселей в одном метре Box2D. Объекты лучше делать от 10 до 1000 пикселей.</summary>
    public const float PixelsPerMeter = 100f;

    /// <summary>Маска «со всеми слоями».</summary>
    public const ulong AllLayers = ulong.MaxValue;

    // Колбэк запросов «что в этой области» — один на все миры, чтобы сборщик мусора его не убрал.
    private static readonly B2OverlapResultFcn s_overlapCallback = CollectOverlap;
    private static readonly List<B2Shape> s_overlapShapes = new();

    private readonly Scene _scene;
    private readonly List<Rigidbody?> _bodies = new();
    private readonly Stack<int> _freeIds = new();
    private readonly List<Rigidbody> _moved = new();
    private readonly List<Collider> _colliders = new();
    private readonly Dictionary<B2Shape, Collider> _shapes = new();
    private readonly List<B2Shape> _removedShapes = new();
    private readonly Dictionary<(B2Shape, B2Shape), float> _impactSpeeds = new();
    private B2World _world;
    private Vector2 _gravity = new(0f, 980f);
    private bool _disposed;

    internal PhysicsWorld(Scene scene)
    {
        _scene = scene;
        var def = new B2WorldDef();
        def.Gravity = ToMeters(_gravity);
        _world = Box2D.CreateWorld(in def);
    }

    /// <summary>Гравитация в пикселях в секунду². (0, 980) — как на Земле при 100 px = 1 м.</summary>
    public Vector2 Gravity
    {
        get => _gravity;
        set
        {
            _gravity = value;
            if (!_disposed)
                _world.SetGravity(ToMeters(value));
        }
    }

    /// <summary>Подшагов за шаг: больше — точнее стопки ящиков, но медленнее. По умолчанию 4.</summary>
    public int SubSteps { get; set; } = 4;

    /// <summary>Рисовать формы коллайдеров поверх мира (зелёные — тела, синие — стены, розовые — триггеры).</summary>
    public bool DebugDraw { get; set; }

    /// <summary>Сколько тел с Rigidbody.</summary>
    public int BodyCount => _bodies.Count - _freeIds.Count;

    /// <summary>Сколько коллайдеров.</summary>
    public int ColliderCount => _colliders.Count;

    /// <summary>Сколько тел сейчас «не спят» (считаются).</summary>
    public int AwakeBodyCount => _disposed ? 0 : _world.GetAwakeBodyCount();

    /// <summary>Время последнего шага физики в миллисекундах.</summary>
    public float StepMs { get; private set; }

    /// <summary>Маска «все слои, кроме перечисленных».</summary>
    public static ulong AllLayersExcept(params ReadOnlySpan<int> layers)
    {
        ulong mask = ulong.MaxValue;
        foreach (int layer in layers)
            mask &= ~(1UL << Math.Clamp(layer, 0, 63));
        return mask;
    }

    /// <summary>Маска из перечисленных слоёв.</summary>
    public static ulong Layers(params ReadOnlySpan<int> layers)
    {
        ulong mask = 0;
        foreach (int layer in layers)
            mask |= 1UL << Math.Clamp(layer, 0, 63);
        return mask;
    }

    // ---------- Запросы ----------

    /// <summary>Луч из from в to: первое, во что он попал. mask — с какими слоями проверять.</summary>
    public bool Raycast(Vector2 from, Vector2 to, out RaycastHit hit, ulong mask = AllLayers)
    {
        hit = default;
        Vector2 delta = to - from;
        if (_disposed || delta.LengthSquared() < 1e-6f)
            return false;

        var result = _world.CastRayClosest(ToMeters(from), ToMeters(delta), CreateQueryFilter(mask));
        if (!result.Hit || !_shapes.TryGetValue(result.ShapeId, out var collider) || collider.World != this)
            return false;

        float fraction = result.Fraction;
        hit = new RaycastHit(collider, ToPixels(result.Point), new Vector2(result.Normal.X, result.Normal.Y),
            delta.Length() * fraction, fraction);
        return true;
    }

    /// <summary>Луч из точки в направлении на заданное расстояние.</summary>
    public bool Raycast(Vector2 origin, Vector2 direction, float distance, out RaycastHit hit, ulong mask = AllLayers)
    {
        hit = default;
        if (direction.LengthSquared() < 1e-12f)
            return false;
        return Raycast(origin, origin + Vector2.Normalize(direction) * distance, out hit, mask);
    }

    /// <summary>Коллайдеры, в которых лежит точка. Возвращает их число (results очищается).</summary>
    public int OverlapPoint(Vector2 point, List<Collider> results, ulong mask = AllLayers)
    {
        results.Clear();
        QueryArea(new RectF(point.X - 0.5f, point.Y - 0.5f, 1f, 1f), mask);
        float2 p = ToMeters(point);
        foreach (var shape in s_overlapShapes)
        {
            if (TryGetLiveCollider(shape, out var collider) && shape.TestPoint(p))
                results.Add(collider);
        }
        return results.Count;
    }

    /// <summary>Коллайдеры, задевающие круг. Возвращает их число (results очищается).</summary>
    public int OverlapCircle(Vector2 center, float radius, List<Collider> results, ulong mask = AllLayers)
    {
        results.Clear();
        QueryArea(new RectF(center.X - radius, center.Y - radius, radius * 2f, radius * 2f), mask);
        float2 c = ToMeters(center);
        float r = radius / PixelsPerMeter;
        foreach (var shape in s_overlapShapes)
        {
            if (!TryGetLiveCollider(shape, out var collider))
                continue;
            float2 closest = shape.GetClosestPoint(c);
            float dx = closest.X - c.X;
            float dy = closest.Y - c.Y;
            if (dx * dx + dy * dy <= r * r)
                results.Add(collider);
        }
        return results.Count;
    }

    /// <summary>Коллайдеры, чьи габариты задевают прямоугольник (быстрая грубая проверка).</summary>
    public int OverlapArea(RectF area, List<Collider> results, ulong mask = AllLayers)
    {
        results.Clear();
        QueryArea(area, mask);
        foreach (var shape in s_overlapShapes)
        {
            if (TryGetLiveCollider(shape, out var collider))
                results.Add(collider);
        }
        return results.Count;
    }

    private void QueryArea(RectF area, ulong mask)
    {
        s_overlapShapes.Clear();
        if (_disposed)
            return;
        var aabb = new B2Aabb
        {
            LowerBound = ToMeters(new Vector2(area.Left, area.Top)),
            UpperBound = ToMeters(new Vector2(area.Right, area.Bottom)),
        };
        _world.OverlapAabb(aabb, CreateQueryFilter(mask), s_overlapCallback, 0);
    }

    private static Bool8 CollectOverlap(B2Shape shape, nint context)
    {
        s_overlapShapes.Add(shape);
        return true;
    }

    private bool TryGetLiveCollider(B2Shape shape, [MaybeNullWhen(false)] out Collider collider)
    {
        if (_shapes.TryGetValue(shape, out collider) && collider.World == this && collider.Owner is { IsDestroyed: false })
            return true;
        collider = null;
        return false;
    }

    private static B2QueryFilter CreateQueryFilter(ulong mask)
    {
        var filter = new B2QueryFilter();
        filter.CategoryBits = ulong.MaxValue;
        filter.MaskBits = mask;
        return filter;
    }

    // ---------- Тела и формы ----------

    internal void AddRigidbody(Rigidbody rb)
    {
        if (_disposed)
            return;

        int id;
        if (_freeIds.Count > 0)
        {
            id = _freeIds.Pop();
            _bodies[id] = rb;
        }
        else
        {
            id = _bodies.Count;
            _bodies.Add(rb);
        }

        rb.Id = id + 1; // 0 в Box2D значит «нет данных»
        rb.World = this;
        var transform = rb.Transform;
        Vector2 position = transform.WorldPosition;
        float rotation = transform.WorldRotation;
        var def = rb.CreateDefinition(position, rotation);
        rb.Body = _world.CreateBody(in def);
        rb.BodyEnabled = true;
        rb.PreviousPosition = rb.CurrentPosition = rb.WrittenPosition = position;
        rb.PreviousRotation = rb.CurrentRotation = rb.WrittenRotation = rotation;

        // Коллайдеры, добавленные раньше Rigidbody, переезжают на тело.
        foreach (var component in rb.GameObject.ComponentList)
        {
            if (component is Collider collider && collider.World == this)
            {
                DetachShape(collider);
                AttachShape(collider);
            }
        }
    }

    internal void RemoveRigidbody(Rigidbody rb)
    {
        if (rb.World != this)
            return;

        // Формы тела удалит Box2D вместе с ним — коллайдеры просто забывают о них.
        var orphans = new List<Collider>();
        foreach (var component in rb.GameObject.ComponentList)
        {
            if (component is Collider collider && ReferenceEquals(collider.AttachedBody, rb))
            {
                if (!collider.Shape.IsNull())
                    _removedShapes.Add(collider.Shape);
                collider.Shape = default;
                collider.AttachedBody = null;
                orphans.Add(collider);
            }
        }

        if (!_disposed && rb.Body.IsValid())
            rb.Body.Dispose();
        int index = rb.Id - 1;
        if (index >= 0 && index < _bodies.Count && ReferenceEquals(_bodies[index], rb))
        {
            _bodies[index] = null;
            _freeIds.Push(index);
        }
        rb.World = null;
        rb.Body = default;
        rb.Id = -1;

        // Убрали только Rigidbody (объект живёт) — его коллайдеры становятся неподвижными стенами.
        if (!_disposed && rb.Owner is { IsDestroyed: false })
        {
            foreach (var collider in orphans)
            {
                if (collider.World == this)
                    AttachShape(collider);
            }
        }
    }

    internal void AddCollider(Collider collider)
    {
        if (_disposed)
            return;
        collider.World = this;
        collider.ListIndex = _colliders.Count;
        _colliders.Add(collider);
        AttachShape(collider);
    }

    internal void RemoveCollider(Collider collider)
    {
        if (collider.World != this)
            return;
        DetachShape(collider);

        // Быстрое удаление: на место удалённого ставим последний.
        int index = collider.ListIndex;
        int last = _colliders.Count - 1;
        if (index >= 0 && index <= last && ReferenceEquals(_colliders[index], collider))
        {
            var moved = _colliders[last];
            _colliders[index] = moved;
            moved.ListIndex = index;
            _colliders.RemoveAt(last);
        }
        collider.ListIndex = -1;
        collider.World = null;
    }

    internal void RebuildCollider(Collider collider)
    {
        if (collider.World != this || _disposed)
            return;
        DetachShape(collider);
        AttachShape(collider);
    }

    private void AttachShape(Collider collider)
    {
        var transform = collider.Transform;
        B2Body body;
        var rb = collider.GameObject.GetComponent<Rigidbody>();
        if (rb is { HasBody: true } && rb.World == this)
        {
            body = rb.Body;
            collider.AttachedBody = rb;
        }
        else
        {
            // Коллайдер без Rigidbody — неподвижная стена со своим статическим телом.
            var bodyDef = new B2BodyDef();
            bodyDef.Type = B2BodyType.Static;
            bodyDef.Position = ToMeters(transform.WorldPosition);
            bodyDef.Rotation = MakeRot(transform.WorldRotation);
            collider.OwnBody = _world.CreateBody(in bodyDef);
            body = collider.OwnBody;
            collider.AttachedBody = null;
        }

        Vector2 scale = Vector2.Abs(transform.WorldScale);
        collider.BuiltScale = scale;
        collider.BuiltPosition = transform.WorldPosition;
        collider.BuiltRotation = transform.WorldRotation;
        var shapeDef = collider.CreateDefinition();
        collider.Shape = collider.CreateShape(body, in shapeDef, scale);
        _shapes[collider.Shape] = collider;
    }

    private void DetachShape(Collider collider)
    {
        if (!collider.Shape.IsNull())
        {
            // Соответствие «форма → коллайдер» живёт до конца следующего шага:
            // так OnCollisionExit / OnTriggerExit дойдут до соседей удалённого объекта.
            _removedShapes.Add(collider.Shape);
            if (!_disposed && collider.Shape.IsValid())
                collider.Shape.Dispose(true);
        }
        collider.Shape = default;

        if (!collider.OwnBody.IsNull())
        {
            if (!_disposed && collider.OwnBody.IsValid())
                collider.OwnBody.Dispose();
            collider.OwnBody = default;
        }
        collider.AttachedBody = null;
    }

    // ---------- Шаг ----------

    internal void Step(float dt)
    {
        if (_disposed)
            return;
        using var profile = CpuProfiler.Scope("Physics.Step");
        long start = Stopwatch.GetTimestamp();

        // 1. Что изменил код игры или редактор: масштаб и положение стен, включение объектов,
        //    перенос через Transform, MovePosition.
        using (CpuProfiler.Scope("Physics.Sync"))
        {
            for (int i = 0; i < _colliders.Count; i++)
                SyncCollider(_colliders[i]);
            for (int i = 0; i < _bodies.Count; i++)
            {
                var rb = _bodies[i];
                if (rb is not null)
                    PrepareBody(rb, dt);
            }
        }

        // 2. Тела, двигавшиеся в прошлом шаге: Transform — точно туда, где тело сейчас.
        for (int i = 0; i < _moved.Count; i++)
        {
            var rb = _moved[i];
            rb.MovedLastStep = false;
            if (rb.World != this)
                continue;
            rb.PreviousPosition = rb.CurrentPosition;
            rb.PreviousRotation = rb.CurrentRotation;
            WriteTransform(rb, rb.CurrentPosition, rb.CurrentRotation);
        }
        _moved.Clear();

        // 3. Шаг Box2D.
        using (CpuProfiler.Scope("Physics.Box2D")) _world.Step(dt, Math.Max(1, SubSteps));

        // 4. Новые положения, события столкновений.
        using (CpuProfiler.Scope("Physics.Events"))
        {
            ReadMoveEvents();
            DispatchContactEvents();
            DispatchSensorEvents();
        }

        // Удалённые формы: их события «расстались» уже разосланы — можно забыть.
        foreach (var shape in _removedShapes)
            _shapes.Remove(shape);
        _removedShapes.Clear();

        long end = Stopwatch.GetTimestamp();
        StepMs = (float)Stopwatch.GetElapsedTime(start, end).TotalMilliseconds;
        CpuProfiler.RecordPhysicsStep(end - start);
    }

    /// <summary>Плавность: Transform тел — между прошлым и текущим шагом физики (alpha 0..1).</summary>
    internal void Interpolate(float alpha)
    {
        if (_disposed)
            return;
        alpha = Math.Clamp(alpha, 0f, 1f);
        for (int i = 0; i < _moved.Count; i++)
        {
            var rb = _moved[i];
            if (rb.World != this || !rb.Interpolate)
                continue;
            Vector2 position = Vector2.Lerp(rb.PreviousPosition, rb.CurrentPosition, alpha);
            float rotation = rb.PreviousRotation + DeltaAngle(rb.PreviousRotation, rb.CurrentRotation) * alpha;
            WriteTransform(rb, position, rotation);
        }
    }

    internal void SyncFromTransform(Rigidbody rb)
    {
        if (rb.World != this || _disposed)
            return;
        Teleport(rb, rb.Transform.WorldPosition, rb.Transform.WorldRotation);
    }

    private void SyncCollider(Collider collider)
    {
        var owner = collider.Owner;
        if (owner is null || owner.IsDestroyed)
            return;
        var transform = owner.Transform;
        if (Vector2.Abs(transform.WorldScale) != collider.BuiltScale)
        {
            RebuildCollider(collider); // форма зависит от масштаба
            return;
        }
        if (collider.OwnBody.IsNull())
            return;
        // Неподвижную стену передвинули (редактор, код) — переносим её тело.
        Vector2 position = transform.WorldPosition;
        float rotation = transform.WorldRotation;
        if (position != collider.BuiltPosition || rotation != collider.BuiltRotation)
        {
            collider.OwnBody.SetTransform(ToMeters(position), MakeRot(rotation));
            collider.BuiltPosition = position;
            collider.BuiltRotation = rotation;
        }
    }

    private void PrepareBody(Rigidbody rb, float dt)
    {
        var owner = rb.Owner;
        if (owner is null || owner.IsDestroyed)
            return;

        bool active = rb.Enabled && owner.IsActiveInHierarchy;
        if (active != rb.BodyEnabled)
        {
            rb.BodyEnabled = active;
            if (active)
                rb.Body.Enable();
            else
                rb.Body.Disable();
        }
        if (!active)
            return;

        // Код игры сам передвинул объект (Transform.Position = ...) — переносим тело.
        var transform = owner.Transform;
        Vector2 position = transform.WorldPosition;
        float rotation = transform.WorldRotation;
        if (position != rb.WrittenPosition || rotation != rb.WrittenRotation)
            Teleport(rb, position, rotation);

        if (rb.HasMoveTarget)
        {
            rb.HasMoveTarget = false;
            var target = new B2Transform { P = ToMeters(rb.MoveTargetPosition), Q = MakeRot(rb.MoveTargetRotation) };
            rb.Body.SetTargetTransform(target, dt);
        }
    }

    private static void Teleport(Rigidbody rb, Vector2 position, float rotation)
    {
        rb.Body.SetTransform(ToMeters(position), MakeRot(rotation));
        rb.Body.SetAwake(true);
        rb.PreviousPosition = rb.CurrentPosition = rb.WrittenPosition = position;
        rb.PreviousRotation = rb.CurrentRotation = rb.WrittenRotation = rotation;
    }

    private static void WriteTransform(Rigidbody rb, Vector2 position, float rotation)
    {
        var transform = rb.Transform;
        if (transform.Parent is null)
        {
            transform.Position = position;
            transform.Rotation = rotation;
            rb.WrittenPosition = position;
            rb.WrittenRotation = rotation;
        }
        else
        {
            transform.WorldPosition = position;
            transform.WorldRotation = rotation;
            // Через родителя значение может чуть округлиться — запоминаем то, что реально получилось.
            rb.WrittenPosition = transform.WorldPosition;
            rb.WrittenRotation = transform.WorldRotation;
        }
    }

    private unsafe void ReadMoveEvents()
    {
        var events = _world.GetBodyEvents();
        for (int i = 0; i < events.MoveCount; i++)
        {
            B2BodyMoveEvent* move = events.MoveEvents + i;
            int index = (int)(nint)move->UserData - 1;
            if ((uint)index >= (uint)_bodies.Count)
                continue;
            var rb = _bodies[index];
            if (rb is null)
                continue;

            rb.CurrentPosition = ToPixels(move->Transform.P);
            rb.CurrentRotation = GetAngle(move->Transform.Q);
            if (!rb.MovedLastStep)
            {
                rb.MovedLastStep = true;
                _moved.Add(rb);
            }
            if (!rb.Interpolate)
                WriteTransform(rb, rb.CurrentPosition, rb.CurrentRotation);
        }
    }

    private unsafe void DispatchContactEvents()
    {
        var events = _world.GetContactEvents();

        // Сила удара приходит отдельными событиями «hit» — запоминаем её для пары форм.
        _impactSpeeds.Clear();
        for (int i = 0; i < events.HitCount; i++)
        {
            B2ContactHitEvent* hit = events.HitEvents + i;
            float speed = hit->ApproachSpeed * PixelsPerMeter;
            _impactSpeeds[(hit->ShapeIdA, hit->ShapeIdB)] = speed;
            _impactSpeeds[(hit->ShapeIdB, hit->ShapeIdA)] = speed;
        }

        for (int i = 0; i < events.BeginCount; i++)
        {
            B2ContactBeginTouchEvent* contact = events.BeginEvents + i;
            if (!_shapes.TryGetValue(contact->ShapeIdA, out var a) || !_shapes.TryGetValue(contact->ShapeIdB, out var b))
                continue;

            var normal = new Vector2(contact->Manifold.Normal.X, contact->Manifold.Normal.Y);
            Vector2 point;
            if (contact->Manifold.PointCount > 0)
            {
                // Points — встроенный массив из двух точек; берём первую.
                ref B2ManifoldPoint first = ref Unsafe.As<B2ManifoldPoint_2, B2ManifoldPoint>(ref contact->Manifold.Points);
                point = ToPixels(first.Point);
            }
            else
            {
                point = (a.Transform.WorldPosition + b.Transform.WorldPosition) / 2f;
            }

            _impactSpeeds.TryGetValue((contact->ShapeIdA, contact->ShapeIdB), out float impact);
            SendCollision(a, new Collision(a, b, normal, point, impact), enter: true);
            SendCollision(b, new Collision(b, a, -normal, point, impact), enter: true);
        }

        for (int i = 0; i < events.EndCount; i++)
        {
            B2ContactEndTouchEvent* contact = events.EndEvents + i;
            if (!_shapes.TryGetValue(contact->ShapeIdA, out var a) || !_shapes.TryGetValue(contact->ShapeIdB, out var b))
                continue;
            SendCollision(a, new Collision(a, b, Vector2.Zero, Vector2.Zero, 0f), enter: false);
            SendCollision(b, new Collision(b, a, Vector2.Zero, Vector2.Zero, 0f), enter: false);
        }
    }

    private unsafe void DispatchSensorEvents()
    {
        var events = _world.GetSensorEvents();

        for (int i = 0; i < events.BeginCount; i++)
        {
            B2SensorBeginTouchEvent* sensor = events.BeginEvents + i;
            if (_shapes.TryGetValue(sensor->SensorShapeId, out var trigger) &&
                _shapes.TryGetValue(sensor->VisitorShapeId, out var visitor))
            {
                SendTrigger(trigger, visitor, enter: true);
                SendTrigger(visitor, trigger, enter: true);
            }
        }

        for (int i = 0; i < events.EndCount; i++)
        {
            B2SensorEndTouchEvent* sensor = events.EndEvents + i;
            if (_shapes.TryGetValue(sensor->SensorShapeId, out var trigger) &&
                _shapes.TryGetValue(sensor->VisitorShapeId, out var visitor))
            {
                SendTrigger(trigger, visitor, enter: false);
                SendTrigger(visitor, trigger, enter: false);
            }
        }
    }

    private static void SendCollision(Collider self, Collision collision, bool enter)
    {
        var owner = self.Owner;
        if (owner is null || owner.IsDestroyed)
            return;
        var components = owner.ComponentList;
        for (int i = 0; i < components.Count; i++)
        {
            var component = components[i];
            if (!component.Enabled)
                continue;
            using var profile = CpuProfiler.Scope(component, enter ? "OnCollisionEnter" : "OnCollisionExit", "Component");
            if (enter)
                component.OnCollisionEnter(collision);
            else
                component.OnCollisionExit(collision);
        }
    }

    private static void SendTrigger(Collider self, Collider other, bool enter)
    {
        var owner = self.Owner;
        if (owner is null || owner.IsDestroyed)
            return;
        var components = owner.ComponentList;
        for (int i = 0; i < components.Count; i++)
        {
            var component = components[i];
            if (!component.Enabled)
                continue;
            using var profile = CpuProfiler.Scope(component, enter ? "OnTriggerEnter" : "OnTriggerExit", "Component");
            if (enter)
                component.OnTriggerEnter(other);
            else
                component.OnTriggerExit(other);
        }
    }

    // ---------- Отладка ----------

    internal void DrawDebug(SpriteBatch sprites)
    {
        if (!DebugDraw || _disposed)
            return;
        var circle = _scene.Game.Content.GetRoundedRect(32);
        var dynamicColor = new Color(0.3f, 0.95f, 0.45f, 0.35f);
        var sleepingColor = new Color(0.6f, 0.6f, 0.6f, 0.35f);
        var kinematicColor = new Color(1f, 0.8f, 0.2f, 0.35f);
        var staticColor = new Color(0.35f, 0.6f, 1f, 0.35f);
        var triggerColor = new Color(1f, 0.35f, 0.85f, 0.3f);

        foreach (var collider in _colliders)
        {
            var owner = collider.Owner;
            if (owner is null || owner.IsDestroyed || !owner.IsActiveInHierarchy || !collider.HasShape)
                continue;

            Color color;
            if (collider.IsTrigger)
                color = triggerColor;
            else if (collider.AttachedBody is not { } rb || rb.Type == BodyType.Static)
                color = staticColor;
            else if (rb.Type == BodyType.Kinematic)
                color = kinematicColor;
            else
                color = rb.IsSleeping ? sleepingColor : dynamicColor;

            var transform = owner.Transform;
            collider.DrawDebug(sprites, circle, transform.WorldPosition, transform.WorldRotation,
                Vector2.Abs(transform.WorldScale), color);
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        foreach (var rb in _bodies)
        {
            if (rb is null)
                continue;
            rb.World = null;
            rb.Body = default;
            rb.Id = -1;
        }
        foreach (var collider in _colliders)
        {
            collider.World = null;
            collider.Shape = default;
            collider.OwnBody = default;
            collider.AttachedBody = null;
            collider.ListIndex = -1;
        }
        _bodies.Clear();
        _freeIds.Clear();
        _moved.Clear();
        _colliders.Clear();
        _shapes.Clear();
        _removedShapes.Clear();
        _world.Dispose(); // вместе со всеми телами и формами
    }

    // ---------- Перевод единиц ----------

    internal static float2 ToMeters(Vector2 pixels) => new(pixels.X / PixelsPerMeter, pixels.Y / PixelsPerMeter);

    internal static Vector2 ToPixels(float2 meters) => new(meters.X * PixelsPerMeter, meters.Y * PixelsPerMeter);

    // Повороты считаем сами: в box2d.dll нет b2MakeRot и b2Rot_GetAngle (в Box2D они встроенные,
    // inline в заголовках), а B2Rot(angle) и GetAngle() из BRUTAL вызывают именно их.
    internal static readonly B2Rot IdentityRot = new() { C = 1f, S = 0f };

    internal static B2Rot MakeRot(float angle)
    {
        var (sin, cos) = MathF.SinCos(angle);
        return new B2Rot { C = cos, S = sin };
    }

    internal static float GetAngle(B2Rot rotation) => MathF.Atan2(rotation.S, rotation.C);

    internal static B2BodyType ToBox2D(BodyType type) => type switch
    {
        BodyType.Kinematic => B2BodyType.Kinematic,
        BodyType.Static => B2BodyType.Static,
        _ => B2BodyType.Dynamic,
    };

    private static float DeltaAngle(float from, float to)
    {
        float delta = (to - from) % MathF.Tau;
        if (delta > MathF.PI)
            delta -= MathF.Tau;
        else if (delta < -MathF.PI)
            delta += MathF.Tau;
        return delta;
    }
}
