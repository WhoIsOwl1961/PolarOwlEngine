using System;
using System.Collections.Generic;

namespace UnityEngine;

/// <summary>Что делать за краями клипа или кривой.</summary>
public enum WrapMode
{
    Default = 0,
    Once = 1,
    Clamp = 1,
    Loop = 2,
    PingPong = 4,
    ClampForever = 8,
}

public enum WeightedMode
{
    None = 0,
    In = 1,
    Out = 2,
    Both = 3,
}

/// <summary>Ключ кривой: время, значение и наклоны слева/справа.</summary>
[Serializable]
public struct Keyframe
{
    public Keyframe(float time, float value)
    {
        this.time = time;
        this.value = value;
        inTangent = 0f;
        outTangent = 0f;
        inWeight = 1f / 3f;
        outWeight = 1f / 3f;
        weightedMode = WeightedMode.None;
    }

    public Keyframe(float time, float value, float inTangent, float outTangent)
        : this(time, value)
    {
        this.inTangent = inTangent;
        this.outTangent = outTangent;
    }

    public Keyframe(float time, float value, float inTangent, float outTangent, float inWeight, float outWeight)
        : this(time, value, inTangent, outTangent)
    {
        this.inWeight = inWeight;
        this.outWeight = outWeight;
    }

    public float time { get; set; }
    public float value { get; set; }
    public float inTangent { get; set; }
    public float outTangent { get; set; }
    public float inWeight { get; set; }
    public float outWeight { get; set; }
    public WeightedMode weightedMode { get; set; }
}

/// <summary>
/// Кривая как в Unity: Evaluate(t) — значение во времени t (кубическая Эрмитова между ключами).
/// AnimationCurve.Linear, EaseInOut, Constant; удобно и для своих «твинов»: curve.Evaluate(t).
/// </summary>
[Serializable]
public class AnimationCurve : IEquatable<AnimationCurve>
{
    private readonly List<Keyframe> _keys = new();

    public AnimationCurve()
    {
    }

    public AnimationCurve(params Keyframe[] keys)
    {
        if (keys is not null)
            _keys.AddRange(keys);
        Sort();
    }

    /// <summary>Все ключи (копия). Присвоение заменяет ключи.</summary>
    public Keyframe[] keys
    {
        get => _keys.ToArray();
        set
        {
            _keys.Clear();
            if (value is not null)
                _keys.AddRange(value);
            Sort();
        }
    }

    public int length => _keys.Count;

    public Keyframe this[int index] => _keys[index];

    public WrapMode preWrapMode { get; set; } = WrapMode.Clamp;

    public WrapMode postWrapMode { get; set; } = WrapMode.Clamp;

    /// <summary>Прямая от (timeStart, valueStart) до (timeEnd, valueEnd).</summary>
    public static AnimationCurve Linear(float timeStart, float valueStart, float timeEnd, float valueEnd)
    {
        if (Mathf.Approximately(timeStart, timeEnd))
            return new AnimationCurve(new Keyframe(timeStart, valueStart));
        float slope = (valueEnd - valueStart) / (timeEnd - timeStart);
        return new AnimationCurve(new Keyframe(timeStart, valueStart, 0f, slope), new Keyframe(timeEnd, valueEnd, slope, 0f));
    }

    /// <summary>Плавно разгоняется и плавно тормозит.</summary>
    public static AnimationCurve EaseInOut(float timeStart, float valueStart, float timeEnd, float valueEnd)
    {
        if (Mathf.Approximately(timeStart, timeEnd))
            return new AnimationCurve(new Keyframe(timeStart, valueStart));
        return new AnimationCurve(new Keyframe(timeStart, valueStart, 0f, 0f), new Keyframe(timeEnd, valueEnd, 0f, 0f));
    }

    public static AnimationCurve Constant(float timeStart, float timeEnd, float value) =>
        new(new Keyframe(timeStart, value, 0f, 0f), new Keyframe(timeEnd, value, 0f, 0f));

    /// <summary>Добавить ключ с плавными наклонами. Возвращает индекс (-1, если ключ на это время уже есть).</summary>
    public int AddKey(float time, float value)
    {
        int index = AddKey(new Keyframe(time, value));
        if (index >= 0)
        {
            SmoothTangents(index, 0f);
            if (index > 0)
                SmoothTangents(index - 1, 0f);
            if (index < _keys.Count - 1)
                SmoothTangents(index + 1, 0f);
        }
        return index;
    }

    public int AddKey(Keyframe key)
    {
        for (int i = 0; i < _keys.Count; i++)
        {
            if (Mathf.Approximately(_keys[i].time, key.time))
                return -1;
        }
        _keys.Add(key);
        Sort();
        return _keys.IndexOf(key);
    }

    public int MoveKey(int index, Keyframe key)
    {
        _keys.RemoveAt(index);
        _keys.Add(key);
        Sort();
        return _keys.IndexOf(key);
    }

    public void RemoveKey(int index) => _keys.RemoveAt(index);

    public void ClearKeys() => _keys.Clear();

    /// <summary>Сгладить наклоны ключа по соседям.</summary>
    public void SmoothTangents(int index, float weight)
    {
        if (index < 0 || index >= _keys.Count)
            return;
        var key = _keys[index];
        float slope;
        if (_keys.Count < 2)
            slope = 0f;
        else if (index == 0)
            slope = Slope(_keys[0], _keys[1]);
        else if (index == _keys.Count - 1)
            slope = Slope(_keys[index - 1], _keys[index]);
        else
            slope = Slope(_keys[index - 1], _keys[index + 1]);
        key.inTangent = slope;
        key.outTangent = slope;
        _keys[index] = key;
    }

    /// <summary>Значение кривой во времени time.</summary>
    public float Evaluate(float time)
    {
        int count = _keys.Count;
        if (count == 0)
            return 0f;
        if (count == 1)
            return _keys[0].value;

        float start = _keys[0].time;
        float end = _keys[count - 1].time;
        float span = end - start;
        if (time < start)
            time = Wrap(time, start, span, preWrapMode);
        else if (time > end)
            time = Wrap(time, start, span, postWrapMode);

        if (time <= start)
            return _keys[0].value;
        if (time >= end)
            return _keys[count - 1].value;

        int i = 1;
        while (i < count - 1 && _keys[i].time < time)
            i++;
        var a = _keys[i - 1];
        var b = _keys[i];
        float dt = b.time - a.time;
        if (dt <= 0f)
            return b.value;
        if (float.IsInfinity(a.outTangent) || float.IsInfinity(b.inTangent))
            return a.value; // ступенька
        float s = (time - a.time) / dt;
        float s2 = s * s;
        float s3 = s2 * s;
        float h00 = 2f * s3 - 3f * s2 + 1f;
        float h10 = s3 - 2f * s2 + s;
        float h01 = -2f * s3 + 3f * s2;
        float h11 = s3 - s2;
        return h00 * a.value + h10 * dt * a.outTangent + h01 * b.value + h11 * dt * b.inTangent;
    }

    public bool Equals(AnimationCurve other)
    {
        if (other is null || other._keys.Count != _keys.Count)
            return false;
        for (int i = 0; i < _keys.Count; i++)
        {
            if (!_keys[i].Equals(other._keys[i]))
                return false;
        }
        return true;
    }

    public override bool Equals(object obj) => obj is AnimationCurve other && Equals(other);

    public override int GetHashCode() => _keys.Count;

    internal float EndTime => _keys.Count == 0 ? 0f : _keys[^1].time;

    private static float Slope(Keyframe a, Keyframe b)
    {
        float dt = b.time - a.time;
        return dt != 0f ? (b.value - a.value) / dt : 0f;
    }

    private static float Wrap(float time, float start, float span, WrapMode mode)
    {
        if (span <= 0f)
            return start;
        return mode switch
        {
            WrapMode.Loop => start + Mathf.Repeat(time - start, span),
            WrapMode.PingPong => start + Mathf.PingPong(time - start, span),
            _ => Mathf.Clamp(time, start, start + span),
        };
    }

    private void Sort() => _keys.Sort((x, y) => x.time.CompareTo(y.time));
}
