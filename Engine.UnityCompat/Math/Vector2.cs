using System;
using System.Globalization;
using NVector2 = System.Numerics.Vector2;
using NVector3 = System.Numerics.Vector3;

namespace UnityEngine;

/// <summary>2D-вектор как в Unity. Неявно превращается в System.Numerics.Vector2 (API движка) и обратно.</summary>
[Serializable]
public struct Vector2 : IEquatable<Vector2>, IFormattable
{
    public const float kEpsilon = 1E-05f;
    public const float kEpsilonNormalSqrt = 1E-15f;

    public float x;
    public float y;

    public Vector2(float x, float y)
    {
        this.x = x;
        this.y = y;
    }

    public float this[int index]
    {
        readonly get => index switch
        {
            0 => x,
            1 => y,
            _ => throw new IndexOutOfRangeException("Invalid Vector2 index!"),
        };
        set
        {
            switch (index)
            {
                case 0: x = value; break;
                case 1: y = value; break;
                default: throw new IndexOutOfRangeException("Invalid Vector2 index!");
            }
        }
    }

    public static Vector2 zero => new(0f, 0f);
    public static Vector2 one => new(1f, 1f);
    public static Vector2 up => new(0f, 1f);
    public static Vector2 down => new(0f, -1f);
    public static Vector2 left => new(-1f, 0f);
    public static Vector2 right => new(1f, 0f);
    public static Vector2 positiveInfinity => new(float.PositiveInfinity, float.PositiveInfinity);
    public static Vector2 negativeInfinity => new(float.NegativeInfinity, float.NegativeInfinity);

    public readonly float magnitude => MathF.Sqrt(x * x + y * y);
    public readonly float sqrMagnitude => x * x + y * y;

    public readonly Vector2 normalized
    {
        get
        {
            var result = this;
            result.Normalize();
            return result;
        }
    }

    public void Set(float newX, float newY)
    {
        x = newX;
        y = newY;
    }

    public void Normalize()
    {
        float length = magnitude;
        if (length > kEpsilon)
            this /= length;
        else
            this = zero;
    }

    public void Scale(Vector2 scale)
    {
        x *= scale.x;
        y *= scale.y;
    }

    public static Vector2 Lerp(Vector2 a, Vector2 b, float t)
    {
        t = Mathf.Clamp01(t);
        return new Vector2(a.x + (b.x - a.x) * t, a.y + (b.y - a.y) * t);
    }

    public static Vector2 LerpUnclamped(Vector2 a, Vector2 b, float t) =>
        new(a.x + (b.x - a.x) * t, a.y + (b.y - a.y) * t);

    public static Vector2 MoveTowards(Vector2 current, Vector2 target, float maxDistanceDelta)
    {
        float dx = target.x - current.x;
        float dy = target.y - current.y;
        float sqr = dx * dx + dy * dy;
        if (sqr == 0f || (maxDistanceDelta >= 0f && sqr <= maxDistanceDelta * maxDistanceDelta))
            return target;
        float distance = MathF.Sqrt(sqr);
        return new Vector2(current.x + dx / distance * maxDistanceDelta, current.y + dy / distance * maxDistanceDelta);
    }

    public static Vector2 Scale(Vector2 a, Vector2 b) => new(a.x * b.x, a.y * b.y);

    public static Vector2 Reflect(Vector2 inDirection, Vector2 inNormal)
    {
        float factor = -2f * Dot(inNormal, inDirection);
        return new Vector2(factor * inNormal.x + inDirection.x, factor * inNormal.y + inDirection.y);
    }

    /// <summary>Перпендикуляр (поворот на 90° против часовой стрелки).</summary>
    public static Vector2 Perpendicular(Vector2 inDirection) => new(-inDirection.y, inDirection.x);

    public static float Dot(Vector2 lhs, Vector2 rhs) => lhs.x * rhs.x + lhs.y * rhs.y;

    /// <summary>Угол между векторами в градусах (0..180).</summary>
    public static float Angle(Vector2 from, Vector2 to)
    {
        float denominator = MathF.Sqrt(from.sqrMagnitude * to.sqrMagnitude);
        if (denominator < kEpsilonNormalSqrt)
            return 0f;
        float dot = Mathf.Clamp(Dot(from, to) / denominator, -1f, 1f);
        return MathF.Acos(dot) * Mathf.Rad2Deg;
    }

    /// <summary>Угол со знаком (-180..180): плюс — против часовой стрелки.</summary>
    public static float SignedAngle(Vector2 from, Vector2 to)
    {
        float unsigned = Angle(from, to);
        float sign = MathF.Sign(from.x * to.y - from.y * to.x);
        return unsigned * (sign == 0f ? 1f : sign);
    }

    public static float Distance(Vector2 a, Vector2 b) => (a - b).magnitude;

    public static Vector2 ClampMagnitude(Vector2 vector, float maxLength)
    {
        float sqr = vector.sqrMagnitude;
        if (sqr > maxLength * maxLength)
        {
            float length = MathF.Sqrt(sqr);
            return new Vector2(vector.x / length * maxLength, vector.y / length * maxLength);
        }
        return vector;
    }

    public static float SqrMagnitude(Vector2 a) => a.sqrMagnitude;

    public static Vector2 Min(Vector2 a, Vector2 b) => new(MathF.Min(a.x, b.x), MathF.Min(a.y, b.y));

    public static Vector2 Max(Vector2 a, Vector2 b) => new(MathF.Max(a.x, b.x), MathF.Max(a.y, b.y));

    public static Vector2 SmoothDamp(Vector2 current, Vector2 target, ref Vector2 currentVelocity, float smoothTime) =>
        SmoothDamp(current, target, ref currentVelocity, smoothTime, float.PositiveInfinity, Time.deltaTime);

    public static Vector2 SmoothDamp(Vector2 current, Vector2 target, ref Vector2 currentVelocity, float smoothTime,
        float maxSpeed, float deltaTime)
    {
        float vx = currentVelocity.x;
        float vy = currentVelocity.y;
        float x = Mathf.SmoothDamp(current.x, target.x, ref vx, smoothTime, maxSpeed, deltaTime);
        float y = Mathf.SmoothDamp(current.y, target.y, ref vy, smoothTime, maxSpeed, deltaTime);
        currentVelocity = new Vector2(vx, vy);
        return new Vector2(x, y);
    }

    public static Vector2 operator +(Vector2 a, Vector2 b) => new(a.x + b.x, a.y + b.y);
    public static Vector2 operator -(Vector2 a, Vector2 b) => new(a.x - b.x, a.y - b.y);
    public static Vector2 operator *(Vector2 a, Vector2 b) => new(a.x * b.x, a.y * b.y);
    public static Vector2 operator /(Vector2 a, Vector2 b) => new(a.x / b.x, a.y / b.y);
    public static Vector2 operator -(Vector2 a) => new(-a.x, -a.y);
    public static Vector2 operator *(Vector2 a, float d) => new(a.x * d, a.y * d);
    public static Vector2 operator *(float d, Vector2 a) => new(a.x * d, a.y * d);
    public static Vector2 operator /(Vector2 a, float d) => new(a.x / d, a.y / d);

    /// <summary>Равны с точностью 1e-5 (как в Unity).</summary>
    public static bool operator ==(Vector2 lhs, Vector2 rhs)
    {
        float dx = lhs.x - rhs.x;
        float dy = lhs.y - rhs.y;
        return dx * dx + dy * dy < kEpsilon * kEpsilon;
    }

    public static bool operator !=(Vector2 lhs, Vector2 rhs) => !(lhs == rhs);

    public static implicit operator Vector2(Vector3 v) => new(v.x, v.y);
    public static implicit operator Vector3(Vector2 v) => new(v.x, v.y, 0f);
    public static implicit operator NVector2(Vector2 v) => new(v.x, v.y);
    public static implicit operator Vector2(NVector2 v) => new(v.X, v.Y);
    public static explicit operator NVector3(Vector2 v) => new(v.x, v.y, 0f);

    public readonly bool Equals(Vector2 other) => x == other.x && y == other.y;
    public override readonly bool Equals(object other) => other is Vector2 v && Equals(v);
    public override readonly int GetHashCode() => x.GetHashCode() ^ (y.GetHashCode() << 2);

    public override readonly string ToString() => ToString(null, null);
    public readonly string ToString(string format) => ToString(format, null);

    public readonly string ToString(string format, IFormatProvider formatProvider)
    {
        format = string.IsNullOrEmpty(format) ? "F2" : format;
        formatProvider ??= CultureInfo.InvariantCulture;
        return $"({x.ToString(format, formatProvider)}, {y.ToString(format, formatProvider)})";
    }
}

/// <summary>Целочисленный 2D-вектор (клетки сетки).</summary>
[Serializable]
public struct Vector2Int : IEquatable<Vector2Int>
{
    public int x;
    public int y;

    public Vector2Int(int x, int y)
    {
        this.x = x;
        this.y = y;
    }

    public static Vector2Int zero => new(0, 0);
    public static Vector2Int one => new(1, 1);
    public static Vector2Int up => new(0, 1);
    public static Vector2Int down => new(0, -1);
    public static Vector2Int left => new(-1, 0);
    public static Vector2Int right => new(1, 0);

    public readonly float magnitude => MathF.Sqrt(x * x + y * y);
    public readonly int sqrMagnitude => x * x + y * y;

    public void Set(int newX, int newY)
    {
        x = newX;
        y = newY;
    }

    public static float Distance(Vector2Int a, Vector2Int b) => (a - b).magnitude;
    public static Vector2Int Min(Vector2Int a, Vector2Int b) => new(Math.Min(a.x, b.x), Math.Min(a.y, b.y));
    public static Vector2Int Max(Vector2Int a, Vector2Int b) => new(Math.Max(a.x, b.x), Math.Max(a.y, b.y));
    public static Vector2Int FloorToInt(Vector2 v) => new(Mathf.FloorToInt(v.x), Mathf.FloorToInt(v.y));
    public static Vector2Int CeilToInt(Vector2 v) => new(Mathf.CeilToInt(v.x), Mathf.CeilToInt(v.y));
    public static Vector2Int RoundToInt(Vector2 v) => new(Mathf.RoundToInt(v.x), Mathf.RoundToInt(v.y));

    public static Vector2Int operator +(Vector2Int a, Vector2Int b) => new(a.x + b.x, a.y + b.y);
    public static Vector2Int operator -(Vector2Int a, Vector2Int b) => new(a.x - b.x, a.y - b.y);
    public static Vector2Int operator -(Vector2Int a) => new(-a.x, -a.y);
    public static Vector2Int operator *(Vector2Int a, int b) => new(a.x * b, a.y * b);
    public static Vector2Int operator *(int b, Vector2Int a) => new(a.x * b, a.y * b);
    public static Vector2Int operator /(Vector2Int a, int b) => new(a.x / b, a.y / b);
    public static bool operator ==(Vector2Int a, Vector2Int b) => a.x == b.x && a.y == b.y;
    public static bool operator !=(Vector2Int a, Vector2Int b) => !(a == b);
    public static implicit operator Vector2(Vector2Int v) => new(v.x, v.y);

    public readonly bool Equals(Vector2Int other) => this == other;
    public override readonly bool Equals(object other) => other is Vector2Int v && Equals(v);
    public override readonly int GetHashCode() => HashCode.Combine(x, y);
    public override readonly string ToString() => $"({x}, {y})";
}
