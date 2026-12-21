using System;
using System.Globalization;
using EngineColor = Engine.Graphics.Color;

namespace UnityEngine;

/// <summary>Цвет как в Unity: r, g, b, a в 0..1. Неявно превращается в цвет движка и обратно.</summary>
[Serializable]
public struct Color : IEquatable<Color>
{
    public float r;
    public float g;
    public float b;
    public float a;

    public Color(float r, float g, float b, float a)
    {
        this.r = r;
        this.g = g;
        this.b = b;
        this.a = a;
    }

    public Color(float r, float g, float b)
        : this(r, g, b, 1f)
    {
    }

    public static Color red => new(1f, 0f, 0f, 1f);
    public static Color green => new(0f, 1f, 0f, 1f);
    public static Color blue => new(0f, 0f, 1f, 1f);
    public static Color white => new(1f, 1f, 1f, 1f);
    public static Color black => new(0f, 0f, 0f, 1f);
    public static Color yellow => new(1f, 0.92156863f, 0.015686275f, 1f);
    public static Color cyan => new(0f, 1f, 1f, 1f);
    public static Color magenta => new(1f, 0f, 1f, 1f);
    public static Color gray => new(0.5f, 0.5f, 0.5f, 1f);
    public static Color grey => new(0.5f, 0.5f, 0.5f, 1f);
    public static Color clear => new(0f, 0f, 0f, 0f);

    public float this[int index]
    {
        readonly get => index switch
        {
            0 => r,
            1 => g,
            2 => b,
            3 => a,
            _ => throw new IndexOutOfRangeException("Invalid Color index(" + index + ")!"),
        };
        set
        {
            switch (index)
            {
                case 0: r = value; break;
                case 1: g = value; break;
                case 2: b = value; break;
                case 3: a = value; break;
                default: throw new IndexOutOfRangeException("Invalid Color index(" + index + ")!");
            }
        }
    }

    /// <summary>Яркость в оттенках серого.</summary>
    public readonly float grayscale => 0.299f * r + 0.587f * g + 0.114f * b;

    public readonly float maxColorComponent => MathF.Max(MathF.Max(r, g), b);

    public static Color Lerp(Color a, Color b, float t) => LerpUnclamped(a, b, Mathf.Clamp01(t));

    public static Color LerpUnclamped(Color a, Color b, float t) => new(
        a.r + (b.r - a.r) * t, a.g + (b.g - a.g) * t, a.b + (b.b - a.b) * t, a.a + (b.a - a.a) * t);

    /// <summary>Цвет из HSV (всё в 0..1).</summary>
    public static Color HSVToRGB(float H, float S, float V) => HSVToRGB(H, S, V, true);

    public static Color HSVToRGB(float H, float S, float V, bool hdr)
    {
        if (S <= 0f)
            return new Color(V, V, V, 1f);
        float h = Mathf.Repeat(H, 1f) * 6f;
        int sector = (int)MathF.Floor(h);
        float f = h - sector;
        float p = V * (1f - S);
        float q = V * (1f - S * f);
        float t = V * (1f - S * (1f - f));
        var color = sector switch
        {
            0 => new Color(V, t, p),
            1 => new Color(q, V, p),
            2 => new Color(p, V, t),
            3 => new Color(p, q, V),
            4 => new Color(t, p, V),
            _ => new Color(V, p, q),
        };
        if (!hdr)
        {
            color.r = Mathf.Clamp01(color.r);
            color.g = Mathf.Clamp01(color.g);
            color.b = Mathf.Clamp01(color.b);
        }
        return color;
    }

    public static void RGBToHSV(Color rgbColor, out float H, out float S, out float V)
    {
        float max = MathF.Max(rgbColor.r, MathF.Max(rgbColor.g, rgbColor.b));
        float min = MathF.Min(rgbColor.r, MathF.Min(rgbColor.g, rgbColor.b));
        float delta = max - min;
        V = max;
        S = max > 0f ? delta / max : 0f;
        if (delta <= 0f)
        {
            H = 0f;
            return;
        }
        float h;
        if (max == rgbColor.r)
            h = (rgbColor.g - rgbColor.b) / delta;
        else if (max == rgbColor.g)
            h = 2f + (rgbColor.b - rgbColor.r) / delta;
        else
            h = 4f + (rgbColor.r - rgbColor.g) / delta;
        H = Mathf.Repeat(h / 6f, 1f);
    }

    public static Color operator +(Color a, Color b) => new(a.r + b.r, a.g + b.g, a.b + b.b, a.a + b.a);
    public static Color operator -(Color a, Color b) => new(a.r - b.r, a.g - b.g, a.b - b.b, a.a - b.a);
    public static Color operator *(Color a, Color b) => new(a.r * b.r, a.g * b.g, a.b * b.b, a.a * b.a);
    public static Color operator *(Color a, float b) => new(a.r * b, a.g * b, a.b * b, a.a * b);
    public static Color operator *(float b, Color a) => a * b;
    public static Color operator /(Color a, float b) => new(a.r / b, a.g / b, a.b / b, a.a / b);
    public static bool operator ==(Color lhs, Color rhs) => (Vector4)lhs == (Vector4)rhs;
    public static bool operator !=(Color lhs, Color rhs) => !(lhs == rhs);

    public static implicit operator Vector4(Color c) => new(c.r, c.g, c.b, c.a);
    public static implicit operator Color(Vector4 v) => new(v.x, v.y, v.z, v.w);
    public static implicit operator EngineColor(Color c) => new(c.r, c.g, c.b, c.a);
    public static implicit operator Color(EngineColor c) => new(c.R, c.G, c.B, c.A);

    public readonly bool Equals(Color other) => r == other.r && g == other.g && b == other.b && a == other.a;
    public override readonly bool Equals(object other) => other is Color c && Equals(c);
    public override readonly int GetHashCode() => HashCode.Combine(r, g, b, a);

    public override readonly string ToString() =>
        string.Format(CultureInfo.InvariantCulture, "RGBA({0:F3}, {1:F3}, {2:F3}, {3:F3})", r, g, b, a);
}

/// <summary>Цвет из байтов 0..255.</summary>
[Serializable]
public struct Color32 : IEquatable<Color32>
{
    public byte r;
    public byte g;
    public byte b;
    public byte a;

    public Color32(byte r, byte g, byte b, byte a)
    {
        this.r = r;
        this.g = g;
        this.b = b;
        this.a = a;
    }

    public static Color32 Lerp(Color32 a, Color32 b, float t) => Color.Lerp(a, b, t);

    public static implicit operator Color32(Color c) => new(ToByte(c.r), ToByte(c.g), ToByte(c.b), ToByte(c.a));
    public static implicit operator Color(Color32 c) => new(c.r / 255f, c.g / 255f, c.b / 255f, c.a / 255f);

    private static byte ToByte(float value) => (byte)Math.Clamp((int)MathF.Round(value * 255f), 0, 255);

    public readonly bool Equals(Color32 other) => r == other.r && g == other.g && b == other.b && a == other.a;
    public override readonly bool Equals(object other) => other is Color32 c && Equals(c);
    public override readonly int GetHashCode() => HashCode.Combine(r, g, b, a);
    public override readonly string ToString() => $"RGBA({r}, {g}, {b}, {a})";
}
