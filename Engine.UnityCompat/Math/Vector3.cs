using System;
using System.Globalization;
using NVector2 = System.Numerics.Vector2;
using NVector3 = System.Numerics.Vector3;

namespace UnityEngine;

/// <summary>3D-вектор как в Unity. В 2D-играх z — глубина (порядок отрисовки), x/y — позиция.</summary>
[Serializable]
public struct Vector3 : IEquatable<Vector3>, IFormattable
{
    public const float kEpsilon = 1E-05f;
    public const float kEpsilonNormalSqrt = 1E-15f;

    public float x;
    public float y;
    public float z;

    public Vector3(float x, float y, float z)
    {
        this.x = x;
        this.y = y;
        this.z = z;
    }

    public Vector3(float x, float y)
    {
        this.x = x;
        this.y = y;
        z = 0f;
    }

    public float this[int index]
    {
        readonly get => index switch
        {
            0 => x,
            1 => y,
            2 => z,
            _ => throw new IndexOutOfRangeException("Invalid Vector3 index!"),
        };
        set
        {
            switch (index)
            {
                case 0: x = value; break;
                case 1: y = value; break;
                case 2: z = value; break;
                default: throw new IndexOutOfRangeException("Invalid Vector3 index!");
            }
        }
    }

    public static Vector3 zero => new(0f, 0f, 0f);
    public static Vector3 one => new(1f, 1f, 1f);
    public static Vector3 up => new(0f, 1f, 0f);
    public static Vector3 down => new(0f, -1f, 0f);
    public static Vector3 left => new(-1f, 0f, 0f);
    public static Vector3 right => new(1f, 0f, 0f);
    public static Vector3 forward => new(0f, 0f, 1f);
    public static Vector3 back => new(0f, 0f, -1f);
    public static Vector3 positiveInfinity => new(float.PositiveInfinity, float.PositiveInfinity, float.PositiveInfinity);
    public static Vector3 negativeInfinity => new(float.NegativeInfinity, float.NegativeInfinity, float.NegativeInfinity);

    public readonly float magnitude => MathF.Sqrt(x * x + y * y + z * z);
    public readonly float sqrMagnitude => x * x + y * y + z * z;

    public readonly Vector3 normalized => Normalize(this);

    public void Set(float newX, float newY, float newZ)
    {
        x = newX;
        y = newY;
        z = newZ;
    }

    public void Normalize() => this = Normalize(this);

    public void Scale(Vector3 scale)
    {
        x *= scale.x;
        y *= scale.y;
        z *= scale.z;
    }

    public static Vector3 Normalize(Vector3 value)
    {
        float length = value.magnitude;
        return length > kEpsilon ? value / length : zero;
    }

    public static Vector3 Lerp(Vector3 a, Vector3 b, float t)
    {
        t = Mathf.Clamp01(t);
        return new Vector3(a.x + (b.x - a.x) * t, a.y + (b.y - a.y) * t, a.z + (b.z - a.z) * t);
    }

    public static Vector3 LerpUnclamped(Vector3 a, Vector3 b, float t) =>
        new(a.x + (b.x - a.x) * t, a.y + (b.y - a.y) * t, a.z + (b.z - a.z) * t);

    /// <summary>Сферическая интерполяция направлений (длина — линейно).</summary>
    public static Vector3 Slerp(Vector3 a, Vector3 b, float t)
    {
        t = Mathf.Clamp01(t);
        float lengthA = a.magnitude;
        float lengthB = b.magnitude;
        if (lengthA < kEpsilon || lengthB < kEpsilon)
            return Lerp(a, b, t);
        Vector3 from = a / lengthA;
        Vector3 to = b / lengthB;
        float dot = Mathf.Clamp(Dot(from, to), -1f, 1f);
        float theta = MathF.Acos(dot) * t;
        Vector3 relative = Normalize(to - from * dot);
        Vector3 direction = from * MathF.Cos(theta) + relative * MathF.Sin(theta);
        return direction * Mathf.LerpUnclamped(lengthA, lengthB, t);
    }

    public static Vector3 MoveTowards(Vector3 current, Vector3 target, float maxDistanceDelta)
    {
        Vector3 delta = target - current;
        float sqr = delta.sqrMagnitude;
        if (sqr == 0f || (maxDistanceDelta >= 0f && sqr <= maxDistanceDelta * maxDistanceDelta))
            return target;
        return current + delta / MathF.Sqrt(sqr) * maxDistanceDelta;
    }

    public static Vector3 SmoothDamp(Vector3 current, Vector3 target, ref Vector3 currentVelocity, float smoothTime) =>
        SmoothDamp(current, target, ref currentVelocity, smoothTime, float.PositiveInfinity, Time.deltaTime);

    public static Vector3 SmoothDamp(Vector3 current, Vector3 target, ref Vector3 currentVelocity, float smoothTime,
        float maxSpeed, float deltaTime)
    {
        float vx = currentVelocity.x, vy = currentVelocity.y, vz = currentVelocity.z;
        var result = new Vector3(
            Mathf.SmoothDamp(current.x, target.x, ref vx, smoothTime, maxSpeed, deltaTime),
            Mathf.SmoothDamp(current.y, target.y, ref vy, smoothTime, maxSpeed, deltaTime),
            Mathf.SmoothDamp(current.z, target.z, ref vz, smoothTime, maxSpeed, deltaTime));
        currentVelocity = new Vector3(vx, vy, vz);
        return result;
    }

    public static Vector3 Scale(Vector3 a, Vector3 b) => new(a.x * b.x, a.y * b.y, a.z * b.z);

    public static Vector3 Cross(Vector3 lhs, Vector3 rhs) => new(
        lhs.y * rhs.z - lhs.z * rhs.y,
        lhs.z * rhs.x - lhs.x * rhs.z,
        lhs.x * rhs.y - lhs.y * rhs.x);

    public static Vector3 Reflect(Vector3 inDirection, Vector3 inNormal) =>
        -2f * Dot(inNormal, inDirection) * inNormal + inDirection;

    public static float Dot(Vector3 lhs, Vector3 rhs) => lhs.x * rhs.x + lhs.y * rhs.y + lhs.z * rhs.z;

    public static Vector3 Project(Vector3 vector, Vector3 onNormal)
    {
        float sqr = Dot(onNormal, onNormal);
        return sqr < Mathf.Epsilon ? zero : onNormal * (Dot(vector, onNormal) / sqr);
    }

    public static Vector3 ProjectOnPlane(Vector3 vector, Vector3 planeNormal) => vector - Project(vector, planeNormal);

    public static float Angle(Vector3 from, Vector3 to)
    {
        float denominator = MathF.Sqrt(from.sqrMagnitude * to.sqrMagnitude);
        if (denominator < kEpsilonNormalSqrt)
            return 0f;
        return MathF.Acos(Mathf.Clamp(Dot(from, to) / denominator, -1f, 1f)) * Mathf.Rad2Deg;
    }

    public static float SignedAngle(Vector3 from, Vector3 to, Vector3 axis)
    {
        float angle = Angle(from, to);
        float sign = MathF.Sign(Dot(axis, Cross(from, to)));
        return angle * (sign == 0f ? 1f : sign);
    }

    public static float Distance(Vector3 a, Vector3 b) => (a - b).magnitude;

    public static Vector3 ClampMagnitude(Vector3 vector, float maxLength)
    {
        float sqr = vector.sqrMagnitude;
        return sqr > maxLength * maxLength ? vector / MathF.Sqrt(sqr) * maxLength : vector;
    }

    public static float Magnitude(Vector3 vector) => vector.magnitude;
    public static float SqrMagnitude(Vector3 vector) => vector.sqrMagnitude;
    public static Vector3 Min(Vector3 a, Vector3 b) => new(MathF.Min(a.x, b.x), MathF.Min(a.y, b.y), MathF.Min(a.z, b.z));
    public static Vector3 Max(Vector3 a, Vector3 b) => new(MathF.Max(a.x, b.x), MathF.Max(a.y, b.y), MathF.Max(a.z, b.z));

    public static Vector3 operator +(Vector3 a, Vector3 b) => new(a.x + b.x, a.y + b.y, a.z + b.z);
    public static Vector3 operator -(Vector3 a, Vector3 b) => new(a.x - b.x, a.y - b.y, a.z - b.z);
    public static Vector3 operator -(Vector3 a) => new(-a.x, -a.y, -a.z);
    public static Vector3 operator *(Vector3 a, float d) => new(a.x * d, a.y * d, a.z * d);
    public static Vector3 operator *(float d, Vector3 a) => new(a.x * d, a.y * d, a.z * d);
    public static Vector3 operator /(Vector3 a, float d) => new(a.x / d, a.y / d, a.z / d);

    public static bool operator ==(Vector3 lhs, Vector3 rhs) => (lhs - rhs).sqrMagnitude < kEpsilon * kEpsilon;
    public static bool operator !=(Vector3 lhs, Vector3 rhs) => !(lhs == rhs);

    public static implicit operator NVector3(Vector3 v) => new(v.x, v.y, v.z);
    public static implicit operator Vector3(NVector3 v) => new(v.X, v.Y, v.Z);
    public static implicit operator NVector2(Vector3 v) => new(v.x, v.y);
    public static implicit operator Vector3(NVector2 v) => new(v.X, v.Y, 0f);

    public readonly bool Equals(Vector3 other) => x == other.x && y == other.y && z == other.z;
    public override readonly bool Equals(object other) => other is Vector3 v && Equals(v);
    public override readonly int GetHashCode() => x.GetHashCode() ^ (y.GetHashCode() << 2) ^ (z.GetHashCode() >> 2);

    public override readonly string ToString() => ToString(null, null);
    public readonly string ToString(string format) => ToString(format, null);

    public readonly string ToString(string format, IFormatProvider formatProvider)
    {
        format = string.IsNullOrEmpty(format) ? "F2" : format;
        formatProvider ??= CultureInfo.InvariantCulture;
        return $"({x.ToString(format, formatProvider)}, {y.ToString(format, formatProvider)}, {z.ToString(format, formatProvider)})";
    }
}

/// <summary>4D-вектор (у спрайта — рамка 9-slice: x = левая, y = нижняя, z = правая, w = верхняя).</summary>
[Serializable]
public struct Vector4 : IEquatable<Vector4>
{
    public const float kEpsilon = 1E-05f;

    public float x;
    public float y;
    public float z;
    public float w;

    public Vector4(float x, float y, float z, float w)
    {
        this.x = x;
        this.y = y;
        this.z = z;
        this.w = w;
    }

    public Vector4(float x, float y, float z)
        : this(x, y, z, 0f)
    {
    }

    public Vector4(float x, float y)
        : this(x, y, 0f, 0f)
    {
    }

    public float this[int index]
    {
        readonly get => index switch
        {
            0 => x,
            1 => y,
            2 => z,
            3 => w,
            _ => throw new IndexOutOfRangeException("Invalid Vector4 index!"),
        };
        set
        {
            switch (index)
            {
                case 0: x = value; break;
                case 1: y = value; break;
                case 2: z = value; break;
                case 3: w = value; break;
                default: throw new IndexOutOfRangeException("Invalid Vector4 index!");
            }
        }
    }

    public static Vector4 zero => new(0f, 0f, 0f, 0f);
    public static Vector4 one => new(1f, 1f, 1f, 1f);

    public readonly float magnitude => MathF.Sqrt(Dot(this, this));
    public readonly float sqrMagnitude => Dot(this, this);

    public static float Dot(Vector4 a, Vector4 b) => a.x * b.x + a.y * b.y + a.z * b.z + a.w * b.w;

    public static Vector4 Lerp(Vector4 a, Vector4 b, float t)
    {
        t = Mathf.Clamp01(t);
        return a + (b - a) * t;
    }

    public static Vector4 operator +(Vector4 a, Vector4 b) => new(a.x + b.x, a.y + b.y, a.z + b.z, a.w + b.w);
    public static Vector4 operator -(Vector4 a, Vector4 b) => new(a.x - b.x, a.y - b.y, a.z - b.z, a.w - b.w);
    public static Vector4 operator -(Vector4 a) => new(-a.x, -a.y, -a.z, -a.w);
    public static Vector4 operator *(Vector4 a, float d) => new(a.x * d, a.y * d, a.z * d, a.w * d);
    public static Vector4 operator *(float d, Vector4 a) => a * d;
    public static Vector4 operator /(Vector4 a, float d) => new(a.x / d, a.y / d, a.z / d, a.w / d);
    public static bool operator ==(Vector4 a, Vector4 b) => (a - b).sqrMagnitude < kEpsilon * kEpsilon;
    public static bool operator !=(Vector4 a, Vector4 b) => !(a == b);

    public static implicit operator Vector4(Vector3 v) => new(v.x, v.y, v.z, 0f);
    public static implicit operator Vector3(Vector4 v) => new(v.x, v.y, v.z);
    public static implicit operator Vector4(Vector2 v) => new(v.x, v.y, 0f, 0f);
    public static implicit operator Vector2(Vector4 v) => new(v.x, v.y);

    public readonly bool Equals(Vector4 other) => x == other.x && y == other.y && z == other.z && w == other.w;
    public override readonly bool Equals(object other) => other is Vector4 v && Equals(v);
    public override readonly int GetHashCode() => HashCode.Combine(x, y, z, w);

    public override readonly string ToString() =>
        string.Format(CultureInfo.InvariantCulture, "({0:F2}, {1:F2}, {2:F2}, {3:F2})", x, y, z, w);
}
