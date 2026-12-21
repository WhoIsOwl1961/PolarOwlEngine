using System;

namespace UnityEngine;

/// <summary>Математика как в Unity (UnityEngine.Mathf): все функции на float.</summary>
public static class Mathf
{
    public const float PI = MathF.PI;
    public const float Infinity = float.PositiveInfinity;
    public const float NegativeInfinity = float.NegativeInfinity;
    public const float Deg2Rad = MathF.PI / 180f;
    public const float Rad2Deg = 180f / MathF.PI;
    public static readonly float Epsilon = float.Epsilon;

    public static float Sin(float f) => MathF.Sin(f);
    public static float Cos(float f) => MathF.Cos(f);
    public static float Tan(float f) => MathF.Tan(f);
    public static float Asin(float f) => MathF.Asin(f);
    public static float Acos(float f) => MathF.Acos(f);
    public static float Atan(float f) => MathF.Atan(f);
    public static float Atan2(float y, float x) => MathF.Atan2(y, x);
    public static float Sqrt(float f) => MathF.Sqrt(f);
    public static float Abs(float f) => MathF.Abs(f);
    public static int Abs(int value) => Math.Abs(value);
    public static float Min(float a, float b) => a < b ? a : b;
    public static int Min(int a, int b) => a < b ? a : b;
    public static float Max(float a, float b) => a > b ? a : b;
    public static int Max(int a, int b) => a > b ? a : b;

    public static float Min(params float[] values)
    {
        if (values.Length == 0)
            return 0f;
        float result = values[0];
        for (int i = 1; i < values.Length; i++)
            if (values[i] < result)
                result = values[i];
        return result;
    }

    public static int Min(params int[] values)
    {
        if (values.Length == 0)
            return 0;
        int result = values[0];
        for (int i = 1; i < values.Length; i++)
            if (values[i] < result)
                result = values[i];
        return result;
    }

    public static float Max(params float[] values)
    {
        if (values.Length == 0)
            return 0f;
        float result = values[0];
        for (int i = 1; i < values.Length; i++)
            if (values[i] > result)
                result = values[i];
        return result;
    }

    public static int Max(params int[] values)
    {
        if (values.Length == 0)
            return 0;
        int result = values[0];
        for (int i = 1; i < values.Length; i++)
            if (values[i] > result)
                result = values[i];
        return result;
    }

    public static float Pow(float f, float p) => MathF.Pow(f, p);
    public static float Exp(float power) => MathF.Exp(power);
    public static float Log(float f, float p) => MathF.Log(f, p);
    public static float Log(float f) => MathF.Log(f);
    public static float Log10(float f) => MathF.Log10(f);
    public static float Ceil(float f) => MathF.Ceiling(f);
    public static float Floor(float f) => MathF.Floor(f);

    /// <summary>Округление; .5 — к чётному, как в Unity.</summary>
    public static float Round(float f) => MathF.Round(f);
    public static int CeilToInt(float f) => (int)MathF.Ceiling(f);
    public static int FloorToInt(float f) => (int)MathF.Floor(f);
    public static int RoundToInt(float f) => (int)MathF.Round(f);

    /// <summary>1 для нуля и положительных, -1 для отрицательных (как в Unity).</summary>
    public static float Sign(float f) => f >= 0f ? 1f : -1f;

    public static float Clamp(float value, float min, float max) => value < min ? min : value > max ? max : value;
    public static int Clamp(int value, int min, int max) => value < min ? min : value > max ? max : value;
    public static float Clamp01(float value) => value < 0f ? 0f : value > 1f ? 1f : value;

    public static float Lerp(float a, float b, float t) => a + (b - a) * Clamp01(t);
    public static float LerpUnclamped(float a, float b, float t) => a + (b - a) * t;

    public static float LerpAngle(float a, float b, float t)
    {
        float delta = Repeat(b - a, 360f);
        if (delta > 180f)
            delta -= 360f;
        return a + delta * Clamp01(t);
    }

    public static float MoveTowards(float current, float target, float maxDelta) =>
        Abs(target - current) <= maxDelta ? target : current + Sign(target - current) * maxDelta;

    public static float MoveTowardsAngle(float current, float target, float maxDelta)
    {
        float delta = DeltaAngle(current, target);
        if (-maxDelta < delta && delta < maxDelta)
            return target;
        target = current + delta;
        return MoveTowards(current, target, maxDelta);
    }

    /// <summary>Плавный переход от from к to: t в 0..1, у краёв скорость нулевая.</summary>
    public static float SmoothStep(float from, float to, float t)
    {
        t = Clamp01(t);
        t = -2f * t * t * t + 3f * t * t;
        return to * t + from * (1f - t);
    }

    public static float Gamma(float value, float absmax, float gamma)
    {
        bool negative = value < 0f;
        float abs = Abs(value);
        if (abs > absmax)
            return negative ? -abs : abs;
        float result = Pow(abs / absmax, gamma) * absmax;
        return negative ? -result : result;
    }

    /// <summary>Почти равны (с учётом погрешности float).</summary>
    public static bool Approximately(float a, float b) =>
        Abs(b - a) < Max(1E-06f * Max(Abs(a), Abs(b)), Epsilon * 8f);

    public static float SmoothDamp(float current, float target, ref float currentVelocity, float smoothTime, float maxSpeed) =>
        SmoothDamp(current, target, ref currentVelocity, smoothTime, maxSpeed, Time.deltaTime);

    public static float SmoothDamp(float current, float target, ref float currentVelocity, float smoothTime) =>
        SmoothDamp(current, target, ref currentVelocity, smoothTime, Infinity, Time.deltaTime);

    public static float SmoothDamp(float current, float target, ref float currentVelocity, float smoothTime,
        float maxSpeed, float deltaTime)
    {
        smoothTime = Max(0.0001f, smoothTime);
        float omega = 2f / smoothTime;
        float x = omega * deltaTime;
        float exp = 1f / (1f + x + 0.48f * x * x + 0.235f * x * x * x);
        float change = current - target;
        float originalTo = target;
        float maxChange = maxSpeed * smoothTime;
        change = Clamp(change, -maxChange, maxChange);
        target = current - change;
        float temp = (currentVelocity + omega * change) * deltaTime;
        currentVelocity = (currentVelocity - omega * temp) * exp;
        float output = target + (change + temp) * exp;
        if (originalTo - current > 0f == output > originalTo)
        {
            output = originalTo;
            currentVelocity = (output - originalTo) / deltaTime;
        }
        return output;
    }

    public static float SmoothDampAngle(float current, float target, ref float currentVelocity, float smoothTime)
    {
        target = current + DeltaAngle(current, target);
        return SmoothDamp(current, target, ref currentVelocity, smoothTime);
    }

    /// <summary>Остаток, всегда в 0..length.</summary>
    public static float Repeat(float t, float length) => Clamp(t - Floor(t / length) * length, 0f, length);

    /// <summary>Туда-обратно: 0 → length → 0 → ...</summary>
    public static float PingPong(float t, float length)
    {
        t = Repeat(t, length * 2f);
        return length - Abs(t - length);
    }

    public static float InverseLerp(float a, float b, float value) =>
        a != b ? Clamp01((value - a) / (b - a)) : 0f;

    /// <summary>Кратчайшая разница углов в градусах (-180..180).</summary>
    public static float DeltaAngle(float current, float target)
    {
        float delta = Repeat(target - current, 360f);
        if (delta > 180f)
            delta -= 360f;
        return delta;
    }

    public static bool IsPowerOfTwo(int value) => value > 0 && (value & (value - 1)) == 0;

    public static int NextPowerOfTwo(int value)
    {
        if (value <= 1)
            return 1;
        value--;
        value |= value >> 1;
        value |= value >> 2;
        value |= value >> 4;
        value |= value >> 8;
        value |= value >> 16;
        return value + 1;
    }

    public static int ClosestPowerOfTwo(int value)
    {
        int next = NextPowerOfTwo(value);
        int previous = next >> 1;
        return value - previous < next - value ? Math.Max(previous, 1) : next;
    }

    /// <summary>Шум Перлина в 0..1 (2D).</summary>
    public static float PerlinNoise(float x, float y) => Clamp01(Perlin.Noise(x, y) * 0.5f + 0.5f);

    private static class Perlin
    {
        private static readonly int[] P = Build();

        private static int[] Build()
        {
            int[] permutation =
            [
                151, 160, 137, 91, 90, 15, 131, 13, 201, 95, 96, 53, 194, 233, 7, 225, 140, 36, 103, 30, 69, 142, 8, 99, 37, 240, 21, 10,
                23, 190, 6, 148, 247, 120, 234, 75, 0, 26, 197, 62, 94, 252, 219, 203, 117, 35, 11, 32, 57, 177, 33, 88, 237, 149, 56, 87,
                174, 20, 125, 136, 171, 168, 68, 175, 74, 165, 71, 134, 139, 48, 27, 166, 77, 146, 158, 231, 83, 111, 229, 122, 60, 211,
                133, 230, 220, 105, 92, 41, 55, 46, 245, 40, 244, 102, 143, 54, 65, 25, 63, 161, 1, 216, 80, 73, 209, 76, 132, 187, 208,
                89, 18, 169, 200, 196, 135, 130, 116, 188, 159, 86, 164, 100, 109, 198, 173, 186, 3, 64, 52, 217, 226, 250, 124, 123, 5,
                202, 38, 147, 118, 126, 255, 82, 85, 212, 207, 206, 59, 227, 47, 16, 58, 17, 182, 189, 28, 42, 223, 183, 170, 213, 119,
                248, 152, 2, 44, 154, 163, 70, 221, 153, 101, 155, 167, 43, 172, 9, 129, 22, 39, 253, 19, 98, 108, 110, 79, 113, 224, 232,
                178, 185, 112, 104, 218, 246, 97, 228, 251, 34, 242, 193, 238, 210, 144, 12, 191, 179, 162, 241, 81, 51, 145, 235, 249,
                14, 239, 107, 49, 192, 214, 31, 181, 199, 106, 157, 184, 84, 204, 176, 115, 121, 50, 45, 127, 4, 150, 254, 138, 236, 205,
                93, 222, 114, 67, 29, 24, 72, 243, 141, 128, 195, 78, 66, 215, 61, 156, 180,
            ];
            var p = new int[512];
            for (int i = 0; i < 512; i++)
                p[i] = permutation[i & 255];
            return p;
        }

        public static float Noise(float x, float y)
        {
            int xi = (int)MathF.Floor(x) & 255;
            int yi = (int)MathF.Floor(y) & 255;
            x -= MathF.Floor(x);
            y -= MathF.Floor(y);
            float u = Fade(x);
            float v = Fade(y);
            int a = P[xi] + yi;
            int b = P[xi + 1] + yi;
            return LerpUnclamped(
                LerpUnclamped(Grad(P[a], x, y), Grad(P[b], x - 1f, y), u),
                LerpUnclamped(Grad(P[a + 1], x, y - 1f), Grad(P[b + 1], x - 1f, y - 1f), u),
                v);
        }

        private static float Fade(float t) => t * t * t * (t * (t * 6f - 15f) + 10f);

        private static float Grad(int hash, float x, float y) => (hash & 3) switch
        {
            0 => x + y,
            1 => -x + y,
            2 => x - y,
            _ => -x - y,
        };
    }
}
