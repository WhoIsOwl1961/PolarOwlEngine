using System.Numerics;

namespace Engine.Scenes;

/*
 * Положение объекта: позиция, поворот, масштаб и иерархия «родитель → дети».
 * Position / Rotation / Scale — относительно родителя (или мира, если родителя нет).
 * Дети двигаются, вращаются и масштабируются вместе с родителем.
 */
public sealed class Transform
{
    // Список детей создаётся только когда они появляются: у большинства объектов детей нет.
    private List<Transform>? _children;

    internal Transform(GameObject gameObject) => GameObject = gameObject;

    public GameObject GameObject { get; }

    /* Позиция относительно родителя. */
    public Vector2 Position { get; set; }

    /* Поворот относительно родителя, в радианах. */
    public float Rotation { get; set; }

    /* Масштаб относительно родителя. */
    public Vector2 Scale { get; set; } = Vector2.One;

    public Transform? Parent { get; private set; }

    public IReadOnlyList<Transform> Children => (IReadOnlyList<Transform>?)_children ?? Array.Empty<Transform>();

    /* Матрица «локальные координаты → координаты родителя». */
    public Matrix3x2 LocalMatrix =>
        Matrix3x2.CreateScale(Scale) *
        Matrix3x2.CreateRotation(Rotation) *
        Matrix3x2.CreateTranslation(Position);

    /* Матрица «локальные координаты → мир». */
    public Matrix3x2 WorldMatrix => Parent is null ? LocalMatrix : LocalMatrix * Parent.WorldMatrix;

    /* Позиция в мире. */
    public Vector2 WorldPosition
    {
        get => Parent is null ? Position : Vector2.Transform(Position, Parent.WorldMatrix);
        set => Position = Parent is null ? value : Vector2.Transform(value, Invert(Parent.WorldMatrix));
    }

    /* Поворот в мире (сумма поворотов по цепочке родителей), в радианах. */
    public float WorldRotation
    {
        get => Parent is null ? Rotation : Rotation + Parent.WorldRotation;
        set => Rotation = Parent is null ? value : value - Parent.WorldRotation;
    }

    /* Масштаб в мире (произведение масштабов по цепочке родителей). */
    public Vector2 WorldScale => Parent is null ? Scale : Scale * Parent.WorldScale;

    /* Направление «вправо» объекта с учётом поворота (единичный вектор). */
    public Vector2 Right
    {
        get
        {
            float angle = WorldRotation;
            return new Vector2(MathF.Cos(angle), MathF.Sin(angle));
        }
    }

    /* Сдвинуть объект (в координатах родителя). */
    public void Translate(Vector2 delta) => Position += delta;

    /*
     * Сменить родителя. keepWorldPosition = true: объект останется там же, где был на экране.
     * null — отцепить от родителя.
     */
    public void SetParent(Transform? parent, bool keepWorldPosition = true)
    {
        if (parent == Parent)
            return;
        for (var p = parent; p is not null; p = p.Parent)
        {
            if (p == this)
                throw new InvalidOperationException("Нельзя сделать объект дочерним самому себе или своему потомку.");
        }
        if (parent is not null && parent.GameObject.Scene != GameObject.Scene)
            throw new InvalidOperationException("Родитель должен быть в той же сцене.");

        Vector2 worldPosition = WorldPosition;
        float worldRotation = WorldRotation;
        Vector2 worldScale = WorldScale;

        Parent?._children?.Remove(this);
        Parent = parent;
        if (parent is not null)
            (parent._children ??= new List<Transform>()).Add(this);

        if (keepWorldPosition)
        {
            WorldPosition = worldPosition;
            WorldRotation = worldRotation;
            Scale = parent is null ? worldScale : worldScale / parent.WorldScale;
        }
    }

    /* Переставить среди детей родителя (слой Unity: порядок отрисовки интерфейса). */
    internal void SetSiblingIndex(int index)
    {
        var siblings = Parent?._children;
        if (siblings is null || !siblings.Remove(this))
            return;
        siblings.Insert(Math.Clamp(index, 0, siblings.Count), this);
    }

    internal void DetachFromParent()
    {
        Parent?._children?.Remove(this);
        Parent = null;
    }

    private static Matrix3x2 Invert(Matrix3x2 matrix) =>
        Matrix3x2.Invert(matrix, out var inverse) ? inverse : Matrix3x2.Identity;
}
