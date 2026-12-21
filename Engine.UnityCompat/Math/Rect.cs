using System;
using System.Globalization;

namespace UnityEngine;

/// <summary>Прямоугольник как в Unity: x, y — левый нижний угол (у спрайта — в пикселях текстуры, снизу вверх).</summary>
[Serializable]
public struct Rect : IEquatable<Rect>
{
    private float _x;
    private float _y;
    private float _width;
    private float _height;

    public Rect(float x, float y, float width, float height)
    {
        _x = x;
        _y = y;
        _width = width;
        _height = height;
    }

    public Rect(Vector2 position, Vector2 size)
        : this(position.x, position.y, size.x, size.y)
    {
    }

    public static Rect zero => new(0f, 0f, 0f, 0f);

    public static Rect MinMaxRect(float xmin, float ymin, float xmax, float ymax) => new(xmin, ymin, xmax - xmin, ymax - ymin);

    public float x { readonly get => _x; set => _x = value; }
    public float y { readonly get => _y; set => _y = value; }
    public float width { readonly get => _width; set => _width = value; }
    public float height { readonly get => _height; set => _height = value; }

    public Vector2 position
    {
        readonly get => new(_x, _y);
        set
        {
            _x = value.x;
            _y = value.y;
        }
    }

    public Vector2 size
    {
        readonly get => new(_width, _height);
        set
        {
            _width = value.x;
            _height = value.y;
        }
    }

    public Vector2 center
    {
        readonly get => new(_x + _width / 2f, _y + _height / 2f);
        set
        {
            _x = value.x - _width / 2f;
            _y = value.y - _height / 2f;
        }
    }

    public Vector2 min
    {
        readonly get => new(xMin, yMin);
        set
        {
            xMin = value.x;
            yMin = value.y;
        }
    }

    public Vector2 max
    {
        readonly get => new(xMax, yMax);
        set
        {
            xMax = value.x;
            yMax = value.y;
        }
    }

    public float xMin
    {
        readonly get => MathF.Min(_x, _x + _width);
        set
        {
            float oldMax = xMax;
            _x = value;
            _width = oldMax - _x;
        }
    }

    public float yMin
    {
        readonly get => MathF.Min(_y, _y + _height);
        set
        {
            float oldMax = yMax;
            _y = value;
            _height = oldMax - _y;
        }
    }

    public float xMax
    {
        readonly get => MathF.Max(_x, _x + _width);
        set => _width = value - _x;
    }

    public float yMax
    {
        readonly get => MathF.Max(_y, _y + _height);
        set => _height = value - _y;
    }

    public void Set(float newX, float newY, float newWidth, float newHeight)
    {
        _x = newX;
        _y = newY;
        _width = newWidth;
        _height = newHeight;
    }

    public readonly bool Contains(Vector2 point) =>
        point.x >= xMin && point.x < xMax && point.y >= yMin && point.y < yMax;

    public readonly bool Contains(Vector3 point) => Contains((Vector2)point);

    public readonly bool Overlaps(Rect other) =>
        other.xMax > xMin && other.xMin < xMax && other.yMax > yMin && other.yMin < yMax;

    public static bool operator ==(Rect a, Rect b) => a.Equals(b);
    public static bool operator !=(Rect a, Rect b) => !a.Equals(b);

    public readonly bool Equals(Rect other) =>
        _x.Equals(other._x) && _y.Equals(other._y) && _width.Equals(other._width) && _height.Equals(other._height);

    public override readonly bool Equals(object other) => other is Rect r && Equals(r);
    public override readonly int GetHashCode() => HashCode.Combine(_x, _y, _width, _height);

    public override readonly string ToString() =>
        string.Format(CultureInfo.InvariantCulture, "(x:{0:F2}, y:{1:F2}, width:{2:F2}, height:{3:F2})", _x, _y, _width, _height);
}

/// <summary>Охватывающий прямоугольник (параллелепипед) в мире: центр и размер.</summary>
[Serializable]
public struct Bounds : IEquatable<Bounds>
{
    private Vector3 _center;
    private Vector3 _extents;

    public Bounds(Vector3 center, Vector3 size)
    {
        _center = center;
        _extents = size * 0.5f;
    }

    public Vector3 center { readonly get => _center; set => _center = value; }

    public Vector3 size { readonly get => _extents * 2f; set => _extents = value * 0.5f; }

    public Vector3 extents { readonly get => _extents; set => _extents = value; }

    public Vector3 min { readonly get => _center - _extents; set => SetMinMax(value, max); }

    public Vector3 max { readonly get => _center + _extents; set => SetMinMax(min, value); }

    public void SetMinMax(Vector3 min, Vector3 max)
    {
        _extents = (max - min) * 0.5f;
        _center = min + _extents;
    }

    public void Encapsulate(Vector3 point) => SetMinMax(Vector3.Min(min, point), Vector3.Max(max, point));

    public void Encapsulate(Bounds bounds)
    {
        Encapsulate(bounds.min);
        Encapsulate(bounds.max);
    }

    public void Expand(float amount) => _extents += new Vector3(amount, amount, amount) * 0.5f;

    /// <summary>Точка внутри (по x и y; z учитывается, только если у границ есть глубина).</summary>
    public readonly bool Contains(Vector3 point)
    {
        Vector3 lo = min, hi = max;
        bool inZ = _extents.z <= 0f || (point.z >= lo.z && point.z <= hi.z);
        return point.x >= lo.x && point.x <= hi.x && point.y >= lo.y && point.y <= hi.y && inZ;
    }

    public readonly bool Intersects(Bounds other)
    {
        Vector3 aMin = min, aMax = max, bMin = other.min, bMax = other.max;
        return aMin.x <= bMax.x && aMax.x >= bMin.x && aMin.y <= bMax.y && aMax.y >= bMin.y
            && aMin.z <= bMax.z && aMax.z >= bMin.z;
    }

    public readonly Vector3 ClosestPoint(Vector3 point) => Vector3.Min(Vector3.Max(point, min), max);

    public static bool operator ==(Bounds a, Bounds b) => a._center == b._center && a._extents == b._extents;
    public static bool operator !=(Bounds a, Bounds b) => !(a == b);

    public readonly bool Equals(Bounds other) => _center.Equals(other._center) && _extents.Equals(other._extents);
    public override readonly bool Equals(object other) => other is Bounds b && Equals(b);
    public override readonly int GetHashCode() => HashCode.Combine(_center, _extents);

    public override readonly string ToString() => $"Center: {_center}, Extents: {_extents}";
}
