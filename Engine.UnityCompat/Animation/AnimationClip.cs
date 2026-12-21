using System;
using System.Collections.Generic;
using System.Reflection;
using EngineComponent = Engine.Scenes.Component;

namespace UnityEngine;

/// <summary>Основа анимируемых «движений» (AnimationClip).</summary>
public class Motion : Object
{
    public bool isLooping => this is AnimationClip clip && clip.wrapMode == WrapMode.Loop;
}

/// <summary>Ключ «ссылочной» кривой: в момент time свойство становится value (например, кадр спрайта).</summary>
[Serializable]
public struct ObjectReferenceKeyframe
{
    public float time;
    public Object value;
}

/// <summary>Событие клипа: в момент time у объекта вызывается метод functionName (как SendMessage).</summary>
[Serializable]
public sealed class AnimationEvent
{
    public float time { get; set; }
    public string functionName { get; set; } = "";
    public string stringParameter { get; set; } = "";
    public float floatParameter { get; set; }
    public int intParameter { get; set; }
    public Object objectReferenceParameter { get; set; }
    public SendMessageOptions messageOptions { get; set; }
    public AnimationState animationState { get; internal set; }
}

public enum SendMessageOptions
{
    RequireReceiver = 0,
    DontRequireReceiver = 1,
}

/// <summary>
/// Анимационный клип, собранный кодом (клипы .anim из Unity не читаются):
/// clip.SetCurve("", typeof(Transform), "localPosition.x", curve) — числовые свойства по кривым;
/// clip.SetObjectReferenceCurve("", typeof(SpriteRenderer), "m_Sprite", кадры) или AnimationClip.FromSprites(...) — покадровая анимация;
/// clip.AddEvent(...) — события. Поддерживаются свойства Transform (localPosition, localScale, localEulerAngles),
/// RectTransform (anchoredPosition, sizeDelta), цвет SpriteRenderer/Image/Text (color.r/g/b/a), m_IsActive, m_Enabled,
/// alpha у CanvasGroup и любые числовые поля/свойства своих скриптов (float, int, bool, Vector2/3, Color по компонентам).
/// </summary>
public sealed class AnimationClip : Motion
{
    internal readonly List<CurveBinding> Curves = new();
    internal readonly List<ReferenceBinding> References = new();
    private readonly List<AnimationEvent> _events = new();
    private float _explicitLength = -1f;

    public AnimationClip()
    {
        name = "New Animation";
    }

    /// <summary>Длина в секундах (последний ключ любой кривой).</summary>
    public float length
    {
        get
        {
            if (_explicitLength >= 0f)
                return _explicitLength;
            float length = 0f;
            foreach (var curve in Curves)
                length = MathF.Max(length, curve.Curve.EndTime);
            foreach (var reference in References)
            {
                // Последний кадр показывается ещё один «шаг» — как в Unity.
                var keys = reference.Keys;
                if (keys.Length > 0)
                    length = MathF.Max(length, keys[^1].time + reference.FrameStep);
            }
            foreach (var animationEvent in _events)
                length = MathF.Max(length, animationEvent.time);
            return length;
        }
        set => _explicitLength = value;
    }

    public float frameRate { get; set; } = 60f;

    /// <summary>Loop — по кругу, PingPong — туда-обратно, Once/Clamp — один раз.</summary>
    public WrapMode wrapMode { get; set; } = WrapMode.Default;

    /// <summary>Зациклен ли клип (здесь можно задать: то же, что wrapMode = Loop).</summary>
    public new bool isLooping
    {
        get => wrapMode is WrapMode.Loop or WrapMode.PingPong;
        set => wrapMode = value ? WrapMode.Loop : WrapMode.Once;
    }

    /// <summary>Клип для компонента Animation (старая система). Здесь клипы работают и в Animation, и в Animator.</summary>
    public bool legacy { get; set; }

    public bool empty => Curves.Count == 0 && References.Count == 0;

    public bool humanMotion => false;

    public Bounds localBounds { get; set; }

    public AnimationEvent[] events
    {
        get => _events.ToArray();
        set
        {
            _events.Clear();
            if (value is not null)
                _events.AddRange(value);
            _events.Sort((a, b) => a.time.CompareTo(b.time));
        }
    }

    /// <summary>
    /// Анимировать свойство: relativePath — путь к ребёнку ("" — сам объект, "Arm/Hand"), type — компонент,
    /// propertyName — свойство ("localPosition.x", "m_Color.a"...). curve = null — убрать кривую.
    /// </summary>
    public void SetCurve(string relativePath, Type type, string propertyName, AnimationCurve curve)
    {
        relativePath ??= "";
        Curves.RemoveAll(c => c.Path == relativePath && c.Type == type && c.Property == propertyName);
        if (curve is not null)
            Curves.Add(new CurveBinding(relativePath, type, propertyName, curve));
    }

    /// <summary>Покадровая смена ссылки (спрайта): в момент keyframes[i].time свойство становится keyframes[i].value.</summary>
    public void SetObjectReferenceCurve(string relativePath, Type type, string propertyName, ObjectReferenceKeyframe[] keyframes)
    {
        relativePath ??= "";
        References.RemoveAll(c => c.Path == relativePath && c.Type == type && c.Property == propertyName);
        if (keyframes is { Length: > 0 })
        {
            var sorted = (ObjectReferenceKeyframe[])keyframes.Clone();
            Array.Sort(sorted, (a, b) => a.time.CompareTo(b.time));
            float step = sorted.Length > 1 ? sorted[^1].time - sorted[^2].time : 1f / frameRate;
            References.Add(new ReferenceBinding(relativePath, type, propertyName, sorted, step));
        }
    }

    public void ClearCurves()
    {
        Curves.Clear();
        References.Clear();
    }

    public void AddEvent(AnimationEvent evt)
    {
        if (evt is null)
            return;
        _events.Add(evt);
        _events.Sort((a, b) => a.time.CompareTo(b.time));
    }

    /// <summary>Поставить объект в позу клипа на момент time.</summary>
    public void SampleAnimation(GameObject go, float time)
    {
        if (go is not null)
            new ClipPlayer(this, go).Sample(time);
    }

    public void EnsureQuaternionContinuity()
    {
    }

    /// <summary>
    /// Покадровая анимация спрайтов: кадр за кадром с частотой framesPerSecond.
    /// target — SpriteRenderer (по умолчанию) или UI.Image.
    /// </summary>
    public static AnimationClip FromSprites(string name, Sprite[] frames, float framesPerSecond, bool loop = true, Type target = null)
    {
        var clip = new AnimationClip { name = name ?? "Sprites", frameRate = framesPerSecond > 0f ? framesPerSecond : 12f };
        clip.wrapMode = loop ? WrapMode.Loop : WrapMode.Once;
        if (frames is { Length: > 0 })
        {
            var keys = new ObjectReferenceKeyframe[frames.Length];
            for (int i = 0; i < frames.Length; i++)
                keys[i] = new ObjectReferenceKeyframe { time = i / clip.frameRate, value = frames[i] };
            clip.SetObjectReferenceCurve("", target ?? typeof(SpriteRenderer), "m_Sprite", keys);
        }
        return clip;
    }

    internal IReadOnlyList<AnimationEvent> EventList => _events;

    internal sealed record CurveBinding(string Path, Type Type, string Property, AnimationCurve Curve);

    internal sealed record ReferenceBinding(string Path, Type Type, string Property, ObjectReferenceKeyframe[] Keys, float FrameStep);
}

/// <summary>Клип, привязанный к объекту: находит детей и свойства один раз, потом только ставит значения.</summary>
internal sealed class ClipPlayer
{
    private readonly AnimationClip _clip;
    private readonly GameObject _root;
    private readonly List<(Action<float> Set, AnimationCurve Curve)> _curves = new();
    private readonly List<(Action<Object> Set, ObjectReferenceKeyframe[] Keys)> _references = new();
    private int _boundCurves = -1;
    private int _boundReferences = -1;

    public ClipPlayer(AnimationClip clip, GameObject root)
    {
        _clip = clip;
        _root = root;
    }

    public AnimationClip Clip => _clip;

    /// <summary>Время клипа с учётом wrapMode (Loop, PingPong, Once).</summary>
    public static float WrapTime(AnimationClip clip, float time, WrapMode fallback = WrapMode.Once)
    {
        float length = clip.length;
        if (length <= 0f)
            return 0f;
        var mode = clip.wrapMode == WrapMode.Default ? fallback : clip.wrapMode;
        return mode switch
        {
            WrapMode.Loop => Mathf.Repeat(time, length),
            WrapMode.PingPong => Mathf.PingPong(time, length),
            _ => Mathf.Clamp(time, 0f, length),
        };
    }

    public void Sample(float time)
    {
        Bind();
        foreach (var (set, curve) in _curves)
            set(curve.Evaluate(time));
        foreach (var (set, keys) in _references)
        {
            Object value = keys[0].value;
            for (int i = 0; i < keys.Length && keys[i].time <= time + 0.0001f; i++)
                value = keys[i].value;
            set(value);
        }
    }

    /// <summary>События клипа на отрезке (from, to] (from &lt; to; при зацикливании вызывающий делит отрезок сам).</summary>
    public void FireEvents(float from, float to, AnimationState state = null)
    {
        foreach (var animationEvent in _clip.EventList)
        {
            if (animationEvent.time > from && animationEvent.time <= to)
            {
                animationEvent.animationState = state;
                SendEvent(_root, animationEvent);
            }
        }
    }

    private void Bind()
    {
        if (_boundCurves == _clip.Curves.Count && _boundReferences == _clip.References.Count)
            return;
        _curves.Clear();
        _references.Clear();
        foreach (var binding in _clip.Curves)
        {
            var setter = AnimationBindings.CreateFloatSetter(_root, binding.Path, binding.Type, binding.Property);
            if (setter is not null)
                _curves.Add((setter, binding.Curve));
        }
        foreach (var binding in _clip.References)
        {
            var setter = AnimationBindings.CreateReferenceSetter(_root, binding.Path, binding.Type, binding.Property);
            if (setter is not null)
                _references.Add((setter, binding.Keys));
        }
        _boundCurves = _clip.Curves.Count;
        _boundReferences = _clip.References.Count;
    }

    /// <summary>Вызвать метод события у скриптов объекта (с подходящим параметром).</summary>
    private static void SendEvent(GameObject target, AnimationEvent animationEvent)
    {
        if (target is null || !target.IsAlive || string.IsNullOrEmpty(animationEvent.functionName))
            return;
        foreach (var component in target.Native.Components)
        {
            if (component is not MonoBehaviour behaviour)
                continue;
            for (var type = behaviour.GetType(); type is not null && type != typeof(MonoBehaviour); type = type.BaseType)
            {
                foreach (var method in type.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    if (method.Name != animationEvent.functionName)
                        continue;
                    var parameters = method.GetParameters();
                    object[] args = parameters.Length switch
                    {
                        0 => null,
                        1 => new[] { ArgumentFor(parameters[0].ParameterType, animationEvent) },
                        _ => null,
                    };
                    if (parameters.Length > 1)
                        continue;
                    try
                    {
                        using var profile = Engine.CpuProfiler.Scope(behaviour, animationEvent.functionName, "Event");
                        method.Invoke(behaviour, args);
                    }
                    catch (TargetInvocationException exception)
                    {
                        Debug.LogException(exception.InnerException ?? exception);
                    }
                    goto nextComponent;
                }
            }
            nextComponent:;
        }
    }

    private static object ArgumentFor(Type type, AnimationEvent animationEvent)
    {
        if (type == typeof(float))
            return animationEvent.floatParameter;
        if (type == typeof(int))
            return animationEvent.intParameter;
        if (type == typeof(string))
            return animationEvent.stringParameter;
        if (type == typeof(AnimationEvent))
            return animationEvent;
        if (type.IsInstanceOfType(animationEvent.objectReferenceParameter))
            return animationEvent.objectReferenceParameter;
        return type.IsValueType ? Activator.CreateInstance(type) : null;
    }
}

/// <summary>Поиск анимируемых свойств по именам Unity ("m_LocalPosition.x", "color.a", "m_IsActive"...).</summary>
internal static class AnimationBindings
{
    private static readonly Dictionary<string, string> Aliases = new(StringComparer.Ordinal)
    {
        ["m_LocalPosition"] = "localPosition",
        ["m_LocalScale"] = "localScale",
        ["m_LocalEulerAngles"] = "localEulerAngles",
        ["localEulerAnglesRaw"] = "localEulerAngles",
        ["localEulerAnglesBaked"] = "localEulerAngles",
        ["m_LocalEulerAnglesHint"] = "localEulerAngles",
        ["m_AnchoredPosition"] = "anchoredPosition",
        ["m_SizeDelta"] = "sizeDelta",
        ["m_AnchorMin"] = "anchorMin",
        ["m_AnchorMax"] = "anchorMax",
        ["m_Pivot"] = "pivot",
        ["m_Color"] = "color",
        ["m_Enabled"] = "enabled",
        ["m_FlipX"] = "flipX",
        ["m_FlipY"] = "flipY",
        ["m_Alpha"] = "alpha",
        ["m_FillAmount"] = "fillAmount",
        ["m_FontSize"] = "fontSize",
        ["m_fontSize"] = "fontSize",
        ["m_fontColor"] = "color",
        ["m_Sprite"] = "sprite",
    };

    public static Action<float> CreateFloatSetter(GameObject root, string path, Type type, string property)
    {
        var go = FindChild(root, path);
        if (go is null || string.IsNullOrEmpty(property))
            return null;

        int dot = property.IndexOf('.');
        string member = Canonical(dot < 0 ? property : property[..dot]);
        string part = dot < 0 ? null : property[(dot + 1)..];

        if (type == typeof(GameObject) || member is "m_IsActive" or "isActive" or "active")
            return value => go.SetActive(value > 0.5f);

        object target = type is null || typeof(Transform).IsAssignableFrom(type) ? go.transform : go.GetComponent(type);
        if (target is null)
        {
            Debug.LogWarning($"Анимация: у «{go.name}» нет компонента {type?.Name} для свойства {property}.");
            return null;
        }
        if (!TryGetMember(target.GetType(), member, out var valueType, out var getter, out var setter))
        {
            Debug.LogWarning($"Анимация: свойство {property} у {target.GetType().Name} не найдено.");
            return null;
        }

        if (part is null)
        {
            if (valueType == typeof(float))
                return v => setter(target, v);
            if (valueType == typeof(int))
                return v => setter(target, (int)MathF.Round(v));
            if (valueType == typeof(bool))
                return v => setter(target, v > 0.5f);
            Debug.LogWarning($"Анимация: свойство {property} ({valueType.Name}) — укажи компонент: {property}.x");
            return null;
        }

        int index = part switch
        {
            "x" or "r" => 0,
            "y" or "g" => 1,
            "z" or "b" => 2,
            "w" or "a" => 3,
            _ => -1,
        };
        if (index < 0)
            return null;
        if (valueType == typeof(Vector2))
            return v => { var c = (Vector2)getter(target); if (index < 2) { c[index] = v; setter(target, c); } };
        if (valueType == typeof(Vector3))
            return v => { var c = (Vector3)getter(target); if (index < 3) { c[index] = v; setter(target, c); } };
        if (valueType == typeof(Vector4))
            return v => { var c = (Vector4)getter(target); c[index] = v; setter(target, c); };
        if (valueType == typeof(Color))
            return v => { var c = (Color)getter(target); c[index] = v; setter(target, c); };
        if (valueType == typeof(Color32))
            return v => { Color c = (Color32)getter(target); c[index] = v; setter(target, (Color32)c); };
        Debug.LogWarning($"Анимация: у {property} тип {valueType.Name} не поддержан.");
        return null;
    }

    public static Action<Object> CreateReferenceSetter(GameObject root, string path, Type type, string property)
    {
        var go = FindChild(root, path);
        if (go is null)
            return null;
        object target = type is null ? null : go.GetComponent(type);
        if (target is null)
        {
            Debug.LogWarning($"Анимация: у «{go.name}» нет компонента {type?.Name} для {property}.");
            return null;
        }
        if (!TryGetMember(target.GetType(), Canonical(property), out var valueType, out _, out var setter))
        {
            Debug.LogWarning($"Анимация: свойство {property} у {target.GetType().Name} не найдено.");
            return null;
        }
        return value =>
        {
            if (value is null || valueType.IsInstanceOfType(value))
                setter(target, value);
        };
    }

    private static GameObject FindChild(GameObject root, string path)
    {
        if (root is null || !root.IsAlive)
            return null;
        if (string.IsNullOrEmpty(path))
            return root;
        var child = root.transform.Find(path);
        if (child is null)
            Debug.LogWarning($"Анимация: у «{root.name}» нет ребёнка «{path}».");
        return child?.gameObject;
    }

    private static string Canonical(string name)
    {
        if (Aliases.TryGetValue(name, out var alias))
            return alias;
        if (name.StartsWith("m_", StringComparison.Ordinal) && name.Length > 2)
            return char.ToLowerInvariant(name[2]) + name[3..];
        return name;
    }

    private static bool TryGetMember(Type type, string name, out Type valueType,
        out Func<object, object> getter, out Action<object, object> setter)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        for (var t = type; t is not null && t != typeof(object) && t != typeof(EngineComponent); t = t.BaseType)
        {
            var property = t.GetProperty(name, flags | BindingFlags.DeclaredOnly);
            if (property is { CanRead: true, CanWrite: true } && property.GetIndexParameters().Length == 0)
            {
                valueType = property.PropertyType;
                getter = property.GetValue;
                setter = property.SetValue;
                return true;
            }
            var field = t.GetField(name, flags | BindingFlags.DeclaredOnly);
            if (field is not null && !field.IsInitOnly)
            {
                valueType = field.FieldType;
                getter = field.GetValue;
                setter = field.SetValue;
                return true;
            }
        }
        valueType = null;
        getter = null;
        setter = null;
        return false;
    }
}
