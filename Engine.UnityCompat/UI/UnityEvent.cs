using System;
using System.Collections.Generic;

namespace UnityEngine.Events;

public delegate void UnityAction();

public delegate void UnityAction<T0>(T0 arg0);

public delegate void UnityAction<T0, T1>(T0 arg0, T1 arg1);

public delegate void UnityAction<T0, T1, T2>(T0 arg0, T1 arg1, T2 arg2);

/// <summary>Основа событий Unity (onClick, onValueChanged). Подписчики — только из кода (AddListener).</summary>
[Serializable]
public abstract class UnityEventBase
{
    public abstract void RemoveAllListeners();

    /// <summary>Подписчиков из инспектора Unity здесь нет.</summary>
    public int GetPersistentEventCount() => 0;

    public string GetPersistentMethodName(int index) => "";

    internal static void Call(Action action)
    {
        try
        {
            action();
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
        }
    }
}

/// <summary>Событие без параметров: button.onClick.AddListener(() => ...).</summary>
[Serializable]
public class UnityEvent : UnityEventBase
{
    private readonly List<UnityAction> _listeners = new();

    public void AddListener(UnityAction call)
    {
        if (call is not null)
            _listeners.Add(call);
    }

    public void RemoveListener(UnityAction call) => _listeners.Remove(call);

    public override void RemoveAllListeners() => _listeners.Clear();

    public void Invoke()
    {
        foreach (var listener in _listeners.ToArray())
        {
            using var profile = Engine.CpuProfiler.ScopeDelegate(listener);
            Call(() => listener());
        }
    }
}

/// <summary>Событие с одним параметром: slider.onValueChanged.AddListener(v => ...).</summary>
[Serializable]
public class UnityEvent<T0> : UnityEventBase
{
    private readonly List<UnityAction<T0>> _listeners = new();

    public void AddListener(UnityAction<T0> call)
    {
        if (call is not null)
            _listeners.Add(call);
    }

    public void RemoveListener(UnityAction<T0> call) => _listeners.Remove(call);

    public override void RemoveAllListeners() => _listeners.Clear();

    public void Invoke(T0 arg0)
    {
        foreach (var listener in _listeners.ToArray())
        {
            using var profile = Engine.CpuProfiler.ScopeDelegate(listener);
            Call(() => listener(arg0));
        }
    }
}

[Serializable]
public class UnityEvent<T0, T1> : UnityEventBase
{
    private readonly List<UnityAction<T0, T1>> _listeners = new();

    public void AddListener(UnityAction<T0, T1> call)
    {
        if (call is not null)
            _listeners.Add(call);
    }

    public void RemoveListener(UnityAction<T0, T1> call) => _listeners.Remove(call);

    public override void RemoveAllListeners() => _listeners.Clear();

    public void Invoke(T0 arg0, T1 arg1)
    {
        foreach (var listener in _listeners.ToArray())
        {
            using var profile = Engine.CpuProfiler.ScopeDelegate(listener);
            Call(() => listener(arg0, arg1));
        }
    }
}

[Serializable]
public class UnityEvent<T0, T1, T2> : UnityEventBase
{
    private readonly List<UnityAction<T0, T1, T2>> _listeners = new();

    public void AddListener(UnityAction<T0, T1, T2> call)
    {
        if (call is not null)
            _listeners.Add(call);
    }

    public void RemoveListener(UnityAction<T0, T1, T2> call) => _listeners.Remove(call);

    public override void RemoveAllListeners() => _listeners.Clear();

    public void Invoke(T0 arg0, T1 arg1, T2 arg2)
    {
        foreach (var listener in _listeners.ToArray())
        {
            using var profile = Engine.CpuProfiler.ScopeDelegate(listener);
            Call(() => listener(arg0, arg1, arg2));
        }
    }
}
