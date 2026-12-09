using System.Numerics;
using Engine.Scenes;

namespace Engine.Physics;

/// <summary>
/// Столкновение двух коллайдеров. Приходит в OnCollisionEnter / OnCollisionExit компонентов объекта.
/// </summary>
public readonly struct Collision
{
    internal Collision(Collider self, Collider other, Vector2 normal, Vector2 point, float impactSpeed)
    {
        Self = self;
        Other = other;
        Normal = normal;
        Point = point;
        ImpactSpeed = impactSpeed;
    }

    /// <summary>Свой коллайдер (их может быть несколько на объекте).</summary>
    public Collider Self { get; }

    /// <summary>Коллайдер, с которым столкнулись.</summary>
    public Collider Other { get; }

    /// <summary>Объект, с которым столкнулись.</summary>
    public GameObject OtherObject => Other.GameObject;

    /// <summary>
    /// Направление удара: единичный вектор от своего объекта к другому.
    /// Например, (0, 1) — другой объект снизу (стоим на нём; ось Y направлена вниз).
    /// В OnCollisionExit — нулевой.
    /// </summary>
    public Vector2 Normal { get; }

    /// <summary>Точка касания в мире (в OnCollisionExit — нулевая).</summary>
    public Vector2 Point { get; }

    /// <summary>
    /// Сила удара: скорость сближения в пикселях в секунду. 0 — мягкое касание (медленнее 100 px/с).
    /// Удобно для звука и урона от падения.
    /// </summary>
    public float ImpactSpeed { get; }
}

/// <summary>Результат луча (Physics.Raycast).</summary>
public readonly struct RaycastHit
{
    internal RaycastHit(Collider collider, Vector2 point, Vector2 normal, float distance, float fraction)
    {
        Collider = collider;
        Point = point;
        Normal = normal;
        Distance = distance;
        Fraction = fraction;
    }

    /// <summary>Во что попал луч.</summary>
    public Collider Collider { get; }

    public GameObject GameObject => Collider.GameObject;

    /// <summary>Точка попадания в мире.</summary>
    public Vector2 Point { get; }

    /// <summary>Нормаль поверхности в точке попадания (смотрит навстречу лучу).</summary>
    public Vector2 Normal { get; }

    /// <summary>Расстояние от начала луча в пикселях.</summary>
    public float Distance { get; }

    /// <summary>Доля длины луча: 0 — в начале, 1 — в конце.</summary>
    public float Fraction { get; }
}

/// <summary>Тип тела.</summary>
public enum BodyType
{
    /// <summary>Падает, толкается, отскакивает — управляется физикой.</summary>
    Dynamic,

    /// <summary>Двигается только кодом (скорость, MovePosition), толкает динамические тела, само не толкается. Платформы, лифты.</summary>
    Kinematic,

    /// <summary>Неподвижное: стены, пол. Коллайдер без Rigidbody тоже статический.</summary>
    Static,
}
