using System;
using System.Collections;
using System.Collections.Generic;
using EngineTransform = Engine.Scenes.Transform;
using NVector2 = System.Numerics.Vector2;

namespace UnityEngine;

/// <summary>Относительно чего двигать и поворачивать.</summary>
public enum Space
{
    World = 0,
    Self = 1,
}

/// <summary>
/// Transform в стиле Unity поверх Transform движка. Координаты — в единицах Unity:
/// Y вверх, (0,0) — центр экрана при камере в нуле, поворот в градусах против часовой стрелки.
/// Перевод в пиксели экрана делается в одном месте — в камере сцены (см. Camera).
/// z хранится здесь (в движке 2D) и задаёт порядок отрисовки: дальше (больше z) — ниже.
/// </summary>
public class Transform : Object, IEnumerable
{
    private readonly GameObject _gameObject;
    private float _localZ;
    private float _localScaleZ = 1f;

    internal Transform(GameObject gameObject) => _gameObject = gameObject;

    /// <summary>Transform движка под обёрткой.</summary>
    public EngineTransform Native => _gameObject.Native.Transform;

    internal override bool IsAlive => _gameObject.IsAlive;

    internal static Transform Wrap(EngineTransform native) => native is null ? null : GameObject.Wrap(native.GameObject).transform;

    public GameObject gameObject => _gameObject;

    public Transform transform => this;

    public override string name
    {
        get => _gameObject.name;
        set => _gameObject.name = value;
    }

    public string tag
    {
        get => _gameObject.tag;
        set => _gameObject.tag = value;
    }

    public bool CompareTag(string tag) => _gameObject.CompareTag(tag);

    /// <summary>Менялся ли Transform (здесь всегда true — флаг не отслеживается).</summary>
    public bool hasChanged { get; set; } = true;

    // ---------- Позиция ----------

    /// <summary>Позиция в мире (у RectTransform интерфейса — пиксели экрана, Y вверх).</summary>
    public virtual Vector3 position
    {
        get => new(Native.WorldPosition.X, Native.WorldPosition.Y, WorldZ);
        set
        {
            Native.WorldPosition = new NVector2(value.x, value.y);
            _localZ = value.z - ParentWorldZ;
        }
    }

    /// <summary>Позиция относительно родителя.</summary>
    public virtual Vector3 localPosition
    {
        get => new(Native.Position.X, Native.Position.Y, _localZ);
        set
        {
            Native.Position = new NVector2(value.x, value.y);
            _localZ = value.z;
        }
    }

    internal float WorldZ => _localZ + ParentWorldZ;

    /// <summary>Свои z и масштаб по z (для превращения в RectTransform).</summary>
    internal float LocalZ
    {
        get => _localZ;
        set => _localZ = value;
    }

    internal float LocalScaleZ
    {
        get => _localScaleZ;
        set => _localScaleZ = value;
    }

    private float ParentWorldZ => parent is { } p ? p.WorldZ : 0f;

    // ---------- Поворот ----------

    /// <summary>Поворот в мире, градусы (в 2D важен только z: против часовой стрелки).</summary>
    public Vector3 eulerAngles
    {
        get => new(0f, 0f, Quaternion.Wrap(Native.WorldRotation * Mathf.Rad2Deg));
        set => Native.WorldRotation = value.z * Mathf.Deg2Rad;
    }

    /// <summary>Поворот относительно родителя, градусы.</summary>
    public Vector3 localEulerAngles
    {
        get => new(0f, 0f, Quaternion.Wrap(Native.Rotation * Mathf.Rad2Deg));
        set => Native.Rotation = value.z * Mathf.Deg2Rad;
    }

    public Quaternion rotation
    {
        get => Quaternion.Euler(0f, 0f, Native.WorldRotation * Mathf.Rad2Deg);
        set => Native.WorldRotation = value.eulerAngles.z * Mathf.Deg2Rad;
    }

    public Quaternion localRotation
    {
        get => Quaternion.Euler(0f, 0f, Native.Rotation * Mathf.Rad2Deg);
        set => Native.Rotation = value.eulerAngles.z * Mathf.Deg2Rad;
    }

    // ---------- Масштаб ----------

    public Vector3 localScale
    {
        get => new(Native.Scale.X, Native.Scale.Y, _localScaleZ);
        set
        {
            Native.Scale = new NVector2(value.x, value.y);
            _localScaleZ = value.z;
        }
    }

    /// <summary>Масштаб в мире (только чтение, как в Unity).</summary>
    public Vector3 lossyScale => new(Native.WorldScale.X, Native.WorldScale.Y, _localScaleZ * (parent?.lossyScale.z ?? 1f));

    // ---------- Направления ----------

    /// <summary>Направление «вправо» (красная ось).</summary>
    public Vector3 right
    {
        get
        {
            float angle = Native.WorldRotation;
            return new Vector3(MathF.Cos(angle), MathF.Sin(angle), 0f);
        }
        set => Native.WorldRotation = MathF.Atan2(value.y, value.x);
    }

    /// <summary>Направление «вверх» (зелёная ось).</summary>
    public Vector3 up
    {
        get
        {
            float angle = Native.WorldRotation;
            return new Vector3(-MathF.Sin(angle), MathF.Cos(angle), 0f);
        }
        set => Native.WorldRotation = MathF.Atan2(-value.x, value.y);
    }

    /// <summary>Вперёд (в 2D — вглубь экрана).</summary>
    public Vector3 forward => Vector3.forward;

    // ---------- Иерархия ----------

    public Transform parent
    {
        get => Wrap(Native.Parent);
        set => SetParent(value, true);
    }

    public Transform root
    {
        get
        {
            var t = Native;
            while (t.Parent is not null)
                t = t.Parent;
            return Wrap(t);
        }
    }

    public int childCount => Native.Children.Count;

    public void SetParent(Transform parent) => SetParent(parent, true);

    /// <summary>Сменить родителя. worldPositionStays = true — объект останется на том же месте в мире.</summary>
    public virtual void SetParent(Transform parent, bool worldPositionStays)
    {
        float worldZ = WorldZ;
        Native.SetParent(parent?.Native, worldPositionStays);
        if (worldPositionStays)
            _localZ = worldZ - ParentWorldZ;
    }

    public void SetPositionAndRotation(Vector3 position, Quaternion rotation)
    {
        this.position = position;
        this.rotation = rotation;
    }

    public void SetLocalPositionAndRotation(Vector3 localPosition, Quaternion localRotation)
    {
        this.localPosition = localPosition;
        this.localRotation = localRotation;
    }

    public Transform GetChild(int index) => Wrap(Native.Children[index]);

    /// <summary>Ребёнок по имени или пути «Ребёнок/Внук».</summary>
    public Transform Find(string path)
    {
        if (string.IsNullOrEmpty(path))
            return null;
        var current = Native;
        foreach (string part in path.Split('/'))
        {
            if (part.Length == 0)
                continue;
            EngineTransform next = null;
            foreach (var child in current.Children)
            {
                if (child.GameObject.Name == part && !child.GameObject.IsDestroyed)
                {
                    next = child;
                    break;
                }
            }
            if (next is null)
                return null;
            current = next;
        }
        return Wrap(current);
    }

    public bool IsChildOf(Transform parent)
    {
        for (var t = Native; t is not null; t = t.Parent)
        {
            if (parent is not null && t == parent.Native)
                return true;
        }
        return false;
    }

    public void DetachChildren()
    {
        var children = new List<EngineTransform>(Native.Children);
        foreach (var child in children)
            Wrap(child).SetParent(null, true);
    }

    /// <summary>Порядок среди братьев (только чтение: движок хранит порядок создания).</summary>
    public int GetSiblingIndex()
    {
        if (Native.Parent is null)
            return 0;
        var siblings = Native.Parent.Children;
        for (int i = 0; i < siblings.Count; i++)
        {
            if (siblings[i] == Native)
                return i;
        }
        return 0;
    }

    /// <summary>Место среди братьев: у интерфейса — порядок отрисовки (позже — выше).</summary>
    public void SetSiblingIndex(int index) => Native.SetSiblingIndex(index);

    public void SetAsFirstSibling() => Native.SetSiblingIndex(0);

    public void SetAsLastSibling() => Native.SetSiblingIndex(int.MaxValue);

    public IEnumerator GetEnumerator()
    {
        var children = new List<EngineTransform>(Native.Children);
        foreach (var child in children)
            yield return Wrap(child);
    }

    // ---------- Движение ----------

    /// <summary>Сдвинуть. По умолчанию — в своих осях (Space.Self), как в Unity.</summary>
    public void Translate(Vector3 translation, Space relativeTo = Space.Self)
    {
        if (relativeTo == Space.World)
            position += translation;
        else
            position += TransformDirection(translation);
    }

    public void Translate(float x, float y, float z, Space relativeTo = Space.Self) =>
        Translate(new Vector3(x, y, z), relativeTo);

    public void Translate(Vector3 translation, Transform relativeTo) =>
        position += relativeTo is null ? translation : relativeTo.TransformDirection(translation);

    /// <summary>Повернуть на углы Эйлера (в 2D — eulers.z градусов против часовой стрелки).</summary>
    public void Rotate(Vector3 eulers, Space relativeTo = Space.Self) => Native.Rotation += eulers.z * Mathf.Deg2Rad;

    public void Rotate(float xAngle, float yAngle, float zAngle, Space relativeTo = Space.Self) =>
        Rotate(new Vector3(xAngle, yAngle, zAngle), relativeTo);

    public void Rotate(Vector3 axis, float angle, Space relativeTo = Space.Self) =>
        Native.Rotation += (axis.z >= 0f ? angle : -angle) * Mathf.Deg2Rad;

    /// <summary>Повернуть вокруг точки мира (в 2D — вокруг оси Z).</summary>
    public void RotateAround(Vector3 point, Vector3 axis, float angle)
    {
        float degrees = axis.z >= 0f ? angle : -angle;
        Quaternion q = Quaternion.Euler(0f, 0f, degrees);
        Vector3 offset = position - point;
        position = point + q * offset;
        Native.WorldRotation += degrees * Mathf.Deg2Rad;
    }

    // ---------- Перевод координат ----------

    /// <summary>Точка из локальных координат объекта в мир.</summary>
    public Vector3 TransformPoint(Vector3 position)
    {
        NVector2 world = NVector2.Transform(new NVector2(position.x, position.y), Native.WorldMatrix);
        return new Vector3(world.X, world.Y, WorldZ + position.z);
    }

    public Vector3 TransformPoint(float x, float y, float z) => TransformPoint(new Vector3(x, y, z));

    /// <summary>Точка из мира в локальные координаты объекта.</summary>
    public Vector3 InverseTransformPoint(Vector3 position)
    {
        if (!System.Numerics.Matrix3x2.Invert(Native.WorldMatrix, out var inverse))
            return Vector3.zero;
        NVector2 local = NVector2.Transform(new NVector2(position.x, position.y), inverse);
        return new Vector3(local.X, local.Y, position.z - WorldZ);
    }

    /// <summary>Направление из локальных осей в мир (без масштаба).</summary>
    public Vector3 TransformDirection(Vector3 direction)
    {
        float angle = Native.WorldRotation;
        float cos = MathF.Cos(angle), sin = MathF.Sin(angle);
        return new Vector3(direction.x * cos - direction.y * sin, direction.x * sin + direction.y * cos, direction.z);
    }

    public Vector3 InverseTransformDirection(Vector3 direction)
    {
        float angle = -Native.WorldRotation;
        float cos = MathF.Cos(angle), sin = MathF.Sin(angle);
        return new Vector3(direction.x * cos - direction.y * sin, direction.x * sin + direction.y * cos, direction.z);
    }

    /// <summary>Вектор из локальных координат в мир (с масштабом).</summary>
    public Vector3 TransformVector(Vector3 vector)
    {
        NVector2 world = NVector2.TransformNormal(new NVector2(vector.x, vector.y), Native.WorldMatrix);
        return new Vector3(world.X, world.Y, vector.z);
    }

    public Vector3 InverseTransformVector(Vector3 vector)
    {
        if (!System.Numerics.Matrix3x2.Invert(Native.WorldMatrix, out var inverse))
            return Vector3.zero;
        NVector2 local = NVector2.TransformNormal(new NVector2(vector.x, vector.y), inverse);
        return new Vector3(local.X, local.Y, vector.z);
    }

    // ---------- Компоненты объекта ----------

    public T GetComponent<T>() => _gameObject.GetComponent<T>();

    public bool TryGetComponent<T>(out T component) => _gameObject.TryGetComponent(out component);

    public T[] GetComponents<T>() => _gameObject.GetComponents<T>();

    public T GetComponentInChildren<T>(bool includeInactive = false) => _gameObject.GetComponentInChildren<T>(includeInactive);

    public T[] GetComponentsInChildren<T>(bool includeInactive = false) => _gameObject.GetComponentsInChildren<T>(includeInactive);

    public T GetComponentInParent<T>(bool includeInactive = false) => _gameObject.GetComponentInParent<T>(includeInactive);
}
