using System.Numerics;
using Engine.Scenes;

namespace Engine.Physics;

/*
 * Столкновение двух коллайдеров. Приходит в OnCollisionEnter / OnCollisionExit компонентов объекта.
 */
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

    /* Свой коллайдер (их может быть несколько на объекте). */
    public Collider Self { get; }

    /* Коллайдер, с которым столкнулись. */
    public Collider Other { get; }

    /* Объект, с которым столкнулись. */
    public GameObject OtherObject => Other.GameObject;

    /*
     * Направление удара: единичный вектор от своего объекта к другому.
     * Например, (0, 1) — другой объект снизу (стоим на нём; ось Y направлена вниз).
     * В OnCollisionExit — нулевой.
     */
    public Vector2 Normal { get; }

    /* Точка касания в мире (в OnCollisionExit — нулевая). */
    public Vector2 Point { get; }

    /*
     * Сила удара: скорость сближения в пикселях в секунду. 0 — мягкое касание (медленнее 100 px/с).
     * Удобно для звука и урона от падения.
     */
    public float ImpactSpeed { get; }
}

/* Результат луча (Physics.Raycast). */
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

    /* Во что попал луч. */
    public Collider Collider { get; }

    public GameObject GameObject => Collider.GameObject;

    /* Точка попадания в мире. */
    public Vector2 Point { get; }

    /* Нормаль поверхности в точке попадания (смотрит навстречу лучу). */
    public Vector2 Normal { get; }

    /* Расстояние от начала луча в пикселях. */
    public float Distance { get; }

    /* Доля длины луча: 0 — в начале, 1 — в конце. */
    public float Fraction { get; }
}

/* Тип тела. */
public enum BodyType
{
    /* Падает, толкается, отскакивает — управляется физикой. */
    Dynamic,

    /* Двигается только кодом (скорость, MovePosition), толкает динамические тела, само не толкается. Платформы, лифты. */
    Kinematic,

    /* Неподвижное: стены, пол. Коллайдер без Rigidbody тоже статический. */
    Static,
}
