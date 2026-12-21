using System;
using System.Globalization;

namespace UnityEngine;

/// <summary>
/// Поворот как в Unity. Углы Эйлера — в градусах, порядок Z → X → Y.
/// В 2D важен только поворот вокруг Z: Quaternion.Euler(0, 0, 90) — на 90° против часовой стрелки.
/// </summary>
[Serializable]
public struct Quaternion : IEquatable<Quaternion>
{
    public const float kEpsilon = 1E-06f;

    public float x;
    public float y;
    public float z;
    public float w;

    public Quaternion(float x, float y, float z, float w)
    {
        this.x = x;
        this.y = y;
        this.z = z;
        this.w = w;
    }

    public static Quaternion identity => new(0f, 0f, 0f, 1f);

    public float this[int index]
    {
        readonly get => index switch
        {
            0 => x,
            1 => y,
            2 => z,
            3 => w,
            _ => throw new IndexOutOfRangeException("Invalid Quaternion index!"),
        };
        set
        {
            switch (index)
            {
                case 0: x = value; break;
                case 1: y = value; break;
                case 2: z = value; break;
                case 3: w = value; break;
                default: throw new IndexOutOfRangeException("Invalid Quaternion index!");
            }
        }
    }

    /// <summary>Углы Эйлера в градусах (0..360).</summary>
    public Vector3 eulerAngles
    {
        readonly get => ToEuler(this);
        set => this = Euler(value);
    }

    public readonly Quaternion normalized => Normalize(this);

    public void Set(float newX, float newY, float newZ, float newW)
    {
        x = newX;
        y = newY;
        z = newZ;
        w = newW;
    }

    public void Normalize() => this = Normalize(this);

    /// <summary>Поворот из углов Эйлера в градусах.</summary>
    public static Quaternion Euler(float x, float y, float z)
    {
        float hx = x * Mathf.Deg2Rad * 0.5f;
        float hy = y * Mathf.Deg2Rad * 0.5f;
        float hz = z * Mathf.Deg2Rad * 0.5f;
        var qx = new Quaternion(MathF.Sin(hx), 0f, 0f, MathF.Cos(hx));
        var qy = new Quaternion(0f, MathF.Sin(hy), 0f, MathF.Cos(hy));
        var qz = new Quaternion(0f, 0f, MathF.Sin(hz), MathF.Cos(hz));
        return qy * qx * qz; // сначала Z, потом X, потом Y — как в Unity
    }

    public static Quaternion Euler(Vector3 euler) => Euler(euler.x, euler.y, euler.z);

    /// <summary>Поворот на angle градусов вокруг оси axis.</summary>
    public static Quaternion AngleAxis(float angle, Vector3 axis)
    {
        Vector3 n = axis.normalized;
        if (n.sqrMagnitude < kEpsilon)
            return identity;
        float half = angle * Mathf.Deg2Rad * 0.5f;
        float s = MathF.Sin(half);
        return new Quaternion(n.x * s, n.y * s, n.z * s, MathF.Cos(half));
    }

    public readonly void ToAngleAxis(out float angle, out Vector3 axis)
    {
        var q = Normalize(this);
        angle = 2f * MathF.Acos(Mathf.Clamp(q.w, -1f, 1f)) * Mathf.Rad2Deg;
        float s = MathF.Sqrt(MathF.Max(0f, 1f - q.w * q.w));
        axis = s < 0.0001f ? Vector3.right : new Vector3(q.x / s, q.y / s, q.z / s);
    }

    /// <summary>Поворот, переводящий направление from в направление to.</summary>
    public static Quaternion FromToRotation(Vector3 fromDirection, Vector3 toDirection)
    {
        Vector3 from = fromDirection.normalized;
        Vector3 to = toDirection.normalized;
        float dot = Vector3.Dot(from, to);
        if (dot >= 1f - kEpsilon)
            return identity;
        if (dot <= -1f + kEpsilon)
        {
            Vector3 axis = Vector3.Cross(Vector3.right, from);
            if (axis.sqrMagnitude < kEpsilon)
                axis = Vector3.Cross(Vector3.up, from);
            return AngleAxis(180f, axis);
        }
        Vector3 cross = Vector3.Cross(from, to);
        return Normalize(new Quaternion(cross.x, cross.y, cross.z, 1f + dot));
    }

    /// <summary>
    /// Поворот «смотреть в forward, верх — upwards». Для 2D обычно нужно
    /// Quaternion.Euler(0, 0, Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg).
    /// </summary>
    public static Quaternion LookRotation(Vector3 forward, Vector3 upwards)
    {
        Vector3 f = forward.normalized;
        if (f.sqrMagnitude < kEpsilon)
            return identity;
        Vector3 r = Vector3.Cross(upwards, f).normalized;
        if (r.sqrMagnitude < kEpsilon)
            return FromToRotation(Vector3.forward, f);
        Vector3 u = Vector3.Cross(f, r);
        float m00 = r.x, m01 = u.x, m02 = f.x;
        float m10 = r.y, m11 = u.y, m12 = f.y;
        float m20 = r.z, m21 = u.z, m22 = f.z;
        float trace = m00 + m11 + m22;
        Quaternion q;
        if (trace > 0f)
        {
            float s = MathF.Sqrt(trace + 1f) * 2f;
            q = new Quaternion((m21 - m12) / s, (m02 - m20) / s, (m10 - m01) / s, 0.25f * s);
        }
        else if (m00 > m11 && m00 > m22)
        {
            float s = MathF.Sqrt(1f + m00 - m11 - m22) * 2f;
            q = new Quaternion(0.25f * s, (m01 + m10) / s, (m02 + m20) / s, (m21 - m12) / s);
        }
        else if (m11 > m22)
        {
            float s = MathF.Sqrt(1f + m11 - m00 - m22) * 2f;
            q = new Quaternion((m01 + m10) / s, 0.25f * s, (m12 + m21) / s, (m02 - m20) / s);
        }
        else
        {
            float s = MathF.Sqrt(1f + m22 - m00 - m11) * 2f;
            q = new Quaternion((m02 + m20) / s, (m12 + m21) / s, 0.25f * s, (m10 - m01) / s);
        }
        return Normalize(q);
    }

    public static Quaternion LookRotation(Vector3 forward) => LookRotation(forward, Vector3.up);

    public static Quaternion Inverse(Quaternion rotation)
    {
        float lengthSq = Dot(rotation, rotation);
        if (lengthSq < kEpsilon)
            return identity;
        return new Quaternion(-rotation.x / lengthSq, -rotation.y / lengthSq, -rotation.z / lengthSq, rotation.w / lengthSq);
    }

    public static float Dot(Quaternion a, Quaternion b) => a.x * b.x + a.y * b.y + a.z * b.z + a.w * b.w;

    /// <summary>Угол между поворотами в градусах.</summary>
    public static float Angle(Quaternion a, Quaternion b)
    {
        float dot = MathF.Min(MathF.Abs(Dot(a, b)), 1f);
        return dot > 1f - kEpsilon ? 0f : MathF.Acos(dot) * 2f * Mathf.Rad2Deg;
    }

    public static Quaternion Normalize(Quaternion q)
    {
        float length = MathF.Sqrt(Dot(q, q));
        return length < Mathf.Epsilon ? identity : new Quaternion(q.x / length, q.y / length, q.z / length, q.w / length);
    }

    public static Quaternion Lerp(Quaternion a, Quaternion b, float t) => LerpUnclamped(a, b, Mathf.Clamp01(t));

    public static Quaternion LerpUnclamped(Quaternion a, Quaternion b, float t)
    {
        if (Dot(a, b) < 0f)
            b = new Quaternion(-b.x, -b.y, -b.z, -b.w);
        return Normalize(new Quaternion(
            a.x + (b.x - a.x) * t, a.y + (b.y - a.y) * t, a.z + (b.z - a.z) * t, a.w + (b.w - a.w) * t));
    }

    public static Quaternion Slerp(Quaternion a, Quaternion b, float t) => SlerpUnclamped(a, b, Mathf.Clamp01(t));

    public static Quaternion SlerpUnclamped(Quaternion a, Quaternion b, float t)
    {
        float cos = Dot(a, b);
        if (cos < 0f)
        {
            b = new Quaternion(-b.x, -b.y, -b.z, -b.w);
            cos = -cos;
        }
        if (cos > 0.9995f)
            return LerpUnclamped(a, b, t);
        float angle = MathF.Acos(cos);
        float sin = MathF.Sin(angle);
        float wa = MathF.Sin((1f - t) * angle) / sin;
        float wb = MathF.Sin(t * angle) / sin;
        return new Quaternion(a.x * wa + b.x * wb, a.y * wa + b.y * wb, a.z * wa + b.z * wb, a.w * wa + b.w * wb);
    }

    public static Quaternion RotateTowards(Quaternion from, Quaternion to, float maxDegreesDelta)
    {
        float angle = Angle(from, to);
        return angle == 0f ? to : SlerpUnclamped(from, to, MathF.Min(1f, maxDegreesDelta / angle));
    }

    public static Quaternion operator *(Quaternion a, Quaternion b) => new(
        a.w * b.x + a.x * b.w + a.y * b.z - a.z * b.y,
        a.w * b.y + a.y * b.w + a.z * b.x - a.x * b.z,
        a.w * b.z + a.z * b.w + a.x * b.y - a.y * b.x,
        a.w * b.w - a.x * b.x - a.y * b.y - a.z * b.z);

    /// <summary>Повернуть точку.</summary>
    public static Vector3 operator *(Quaternion rotation, Vector3 point)
    {
        float x2 = rotation.x * 2f, y2 = rotation.y * 2f, z2 = rotation.z * 2f;
        float xx = rotation.x * x2, yy = rotation.y * y2, zz = rotation.z * z2;
        float xy = rotation.x * y2, xz = rotation.x * z2, yz = rotation.y * z2;
        float wx = rotation.w * x2, wy = rotation.w * y2, wz = rotation.w * z2;
        return new Vector3(
            (1f - (yy + zz)) * point.x + (xy - wz) * point.y + (xz + wy) * point.z,
            (xy + wz) * point.x + (1f - (xx + zz)) * point.y + (yz - wx) * point.z,
            (xz - wy) * point.x + (yz + wx) * point.y + (1f - (xx + yy)) * point.z);
    }

    public static bool operator ==(Quaternion a, Quaternion b) => Dot(a, b) > 1f - kEpsilon;
    public static bool operator !=(Quaternion a, Quaternion b) => !(a == b);

    private static Vector3 ToEuler(Quaternion q)
    {
        q = Normalize(q);
        // Матрица поворота R = Ry · Rx · Rz.
        float m00 = 1f - 2f * (q.y * q.y + q.z * q.z);
        float m02 = 2f * (q.x * q.z + q.w * q.y);
        float m10 = 2f * (q.x * q.y + q.w * q.z);
        float m11 = 1f - 2f * (q.x * q.x + q.z * q.z);
        float m12 = 2f * (q.y * q.z - q.w * q.x);
        float m20 = 2f * (q.x * q.z - q.w * q.y);
        float m22 = 1f - 2f * (q.x * q.x + q.y * q.y);

        float sx = Mathf.Clamp(-m12, -1f, 1f);
        float ex = MathF.Asin(sx);
        float ey, ez;
        if (MathF.Abs(sx) < 0.99999f)
        {
            ey = MathF.Atan2(m02, m22);
            ez = MathF.Atan2(m10, m11);
        }
        else
        {
            ey = MathF.Atan2(-m20, m00);
            ez = 0f;
        }
        return new Vector3(Wrap(ex * Mathf.Rad2Deg), Wrap(ey * Mathf.Rad2Deg), Wrap(ez * Mathf.Rad2Deg));
    }

    /// <summary>Угол в 0..360.</summary>
    internal static float Wrap(float degrees)
    {
        degrees %= 360f;
        if (degrees < 0f)
            degrees += 360f;
        if (degrees >= 360f - 0.0001f)
            degrees = 0f;
        return degrees;
    }

    public readonly bool Equals(Quaternion other) => x == other.x && y == other.y && z == other.z && w == other.w;
    public override readonly bool Equals(object other) => other is Quaternion q && Equals(q);
    public override readonly int GetHashCode() => HashCode.Combine(x, y, z, w);

    public override readonly string ToString() =>
        string.Format(CultureInfo.InvariantCulture, "({0:F5}, {1:F5}, {2:F5}, {3:F5})", x, y, z, w);
}
