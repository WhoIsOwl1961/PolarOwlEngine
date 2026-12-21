using System;

namespace UnityEngine;

/// <summary>
/// Случайные числа как в Unity. Range(float, float) — включая max; Range(int, int) — max не включается.
/// В проектах с System в using пиши UnityEngine.Random или включи OwlUnityCompat (там есть псевдоним Random).
/// </summary>
public static class Random
{
    private static System.Random s_random = new();
    private static int s_seed = Environment.TickCount;

    /// <summary>Задать зерно: одна и та же последовательность при каждом запуске.</summary>
    public static void InitState(int seed)
    {
        s_seed = seed;
        s_random = new System.Random(seed);
    }

    public static int seed
    {
        get => s_seed;
        set => InitState(value);
    }

    /// <summary>Случайное число от 0 до 1 включительно.</summary>
    public static float value => (float)(s_random.Next(0, 16777217) / 16777216.0);

    /// <summary>От min до max включительно.</summary>
    public static float Range(float minInclusive, float maxInclusive) =>
        minInclusive + (maxInclusive - minInclusive) * value;

    /// <summary>От min (включая) до max (не включая). Если min == max — вернётся min.</summary>
    public static int Range(int minInclusive, int maxExclusive)
    {
        if (minInclusive == maxExclusive)
            return minInclusive;
        if (minInclusive > maxExclusive)
            return maxExclusive + 1 + s_random.Next(0, minInclusive - maxExclusive);
        return s_random.Next(minInclusive, maxExclusive);
    }

    /// <summary>Случайная точка внутри круга радиуса 1.</summary>
    public static Vector2 insideUnitCircle
    {
        get
        {
            float angle = (float)(s_random.NextDouble() * Math.PI * 2.0);
            float radius = MathF.Sqrt((float)s_random.NextDouble());
            return new Vector2(MathF.Cos(angle) * radius, MathF.Sin(angle) * radius);
        }
    }

    /// <summary>Случайная точка на сфере радиуса 1.</summary>
    public static Vector3 onUnitSphere
    {
        get
        {
            float z = (float)(s_random.NextDouble() * 2.0 - 1.0);
            float angle = (float)(s_random.NextDouble() * Math.PI * 2.0);
            float r = MathF.Sqrt(1f - z * z);
            return new Vector3(r * MathF.Cos(angle), r * MathF.Sin(angle), z);
        }
    }

    public static Vector3 insideUnitSphere => onUnitSphere * MathF.Cbrt((float)s_random.NextDouble());

    public static Quaternion rotation => Quaternion.Euler(Range(0f, 360f), Range(0f, 360f), Range(0f, 360f));

    public static Quaternion rotationUniform => rotation;

    public static Color ColorHSV() => ColorHSV(0f, 1f, 0f, 1f, 0f, 1f, 1f, 1f);

    public static Color ColorHSV(float hueMin, float hueMax) => ColorHSV(hueMin, hueMax, 0f, 1f, 0f, 1f, 1f, 1f);

    public static Color ColorHSV(float hueMin, float hueMax, float saturationMin, float saturationMax) =>
        ColorHSV(hueMin, hueMax, saturationMin, saturationMax, 0f, 1f, 1f, 1f);

    public static Color ColorHSV(float hueMin, float hueMax, float saturationMin, float saturationMax, float valueMin, float valueMax) =>
        ColorHSV(hueMin, hueMax, saturationMin, saturationMax, valueMin, valueMax, 1f, 1f);

    public static Color ColorHSV(float hueMin, float hueMax, float saturationMin, float saturationMax,
        float valueMin, float valueMax, float alphaMin, float alphaMax)
    {
        var color = Color.HSVToRGB(
            Mathf.Lerp(hueMin, hueMax, value),
            Mathf.Lerp(saturationMin, saturationMax, value),
            Mathf.Lerp(valueMin, valueMax, value), true);
        color.a = Mathf.Lerp(alphaMin, alphaMax, value);
        return color;
    }
}
