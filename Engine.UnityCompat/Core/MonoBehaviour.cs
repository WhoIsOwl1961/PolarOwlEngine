using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Engine.Serialization;

namespace UnityEngine;

/// <summary>
/// Скрипт в стиле Unity. Пиши обычные методы Unity — они вызываются сами (приватные тоже):
/// Awake, OnEnable, Start (можно IEnumerator), Update, FixedUpdate, LateUpdate, OnDisable, OnDestroy,
/// OnMouseDown/Up/UpAsButton/Enter/Exit/Over/Drag (по спрайту под курсором), OnApplicationQuit.
/// Корутины: StartCoroutine(IEnumerator), StopCoroutine, StopAllCoroutines; они идут в Update объекта
/// и останавливаются при Destroy и выключении объекта (SetActive(false)).
/// </summary>
public class MonoBehaviour : Behaviour
{
    [NonSerialized] private readonly Delegate[] _handlers;
    [NonSerialized] private bool _enabled = true;
    [NonSerialized] private bool _awoken;
    [NonSerialized] private bool _started;
    [NonSerialized] private bool _onEnableCalled;
    [NonSerialized] private bool _destroyed;
    [NonSerialized] private List<Coroutine> _coroutines;
    [NonSerialized] private List<InvokeEntry> _invokes;

    public MonoBehaviour()
    {
        _handlers = Messages.Bind(this);
        bool mouse = false;
        for (var message = Message.OnMouseDown; message <= Message.OnMouseDrag; message++)
            mouse |= _handlers[(int)message] is not null;
        HandlesMouse = mouse;
    }

    /// <summary>У скрипта есть OnMouseDown/Up/Enter/Exit/Over/Drag — его объект ловит мышь.</summary>
    internal bool HandlesMouse { get; }

    /// <summary>Debug.Log из скрипта.</summary>
    public static void print(object message) => Debug.Log(message);

    [DontSave]
    public bool useGUILayout { get; set; } = true;

    [DontSave]
    public bool runInEditMode { get; set; }

    // ---------- enabled ----------

    internal override bool GetEnabledState() => _enabled;

    internal override void SetEnabledState(bool value)
    {
        if (_enabled == value)
            return;
        _enabled = value;
        if (!_awoken || _destroyed || !IsObjectActive)
            return;
        if (value)
            CallOnEnable();
        else if (_onEnableCalled)
            CallOnDisable();
    }

    /// <summary>Объект жив и активен с учётом родителей.</summary>
    internal bool IsActiveForMessages => IsObjectActive;

    private bool IsObjectActive => IsAlive && Owner.IsActiveInHierarchy;

    // ---------- Жизненный цикл (вызывает движок) ----------

    protected internal sealed override void Awake()
    {
        if (UnityRuntime.TryDeferAwake(this))
            return; // Instantiate: Awake после копирования всех компонентов
        UnityRuntime.EnsureAttached(Owner.Scene);
        if (IsObjectActive)
            RunAwake(); // иначе — при включении объекта (как в Unity)
    }

    /// <summary>Отложенный Awake (после Instantiate).</summary>
    internal void RunDeferredAwake()
    {
        if (!_awoken && !_destroyed && IsObjectActive)
            RunAwake();
    }

    protected internal sealed override void Start()
    {
        if (!_awoken)
            RunAwake();
        if (_enabled && !_started && !_destroyed)
            RunStart();
    }

    protected internal sealed override void Update(float dt)
    {
        UnityRuntime.Tick();
        if (_destroyed)
            return;
        if (_enabled)
        {
            if (!_started)
                RunStart();
            Send(Message.Update);
        }
        TickInvokes();
        TickCoroutines();
    }

    protected internal sealed override void FixedUpdate(float dt)
    {
        if (!_enabled || !_started || _destroyed || _handlers[(int)Message.FixedUpdate] is null || UnityEngine.Time.timeScale <= 0f)
            return;
        UnityEngine.Time.InFixedStep = true;
        try
        {
            Send(Message.FixedUpdate);
        }
        finally
        {
            UnityEngine.Time.InFixedStep = false;
        }
    }

    protected internal sealed override void LateUpdate(float dt)
    {
        if (_enabled && _started && !_destroyed)
            Send(Message.LateUpdate);
    }

    protected internal sealed override void OnDestroy()
    {
        if (_destroyed)
            return;
        _destroyed = true;
        if (_onEnableCalled)
            CallOnDisable();
        StopAllCoroutines();
        _invokes?.Clear();
        if (_awoken)
            Send(Message.OnDestroy);
    }

    private void RunAwake()
    {
        _awoken = true;
        Send(Message.Awake);
        if (_enabled && !_destroyed && IsObjectActive)
            CallOnEnable();
    }

    private void RunStart()
    {
        _started = true;
        Send(Message.Start);
    }

    private void CallOnEnable()
    {
        _onEnableCalled = true;
        Send(Message.OnEnable);
    }

    private void CallOnDisable()
    {
        _onEnableCalled = false;
        Send(Message.OnDisable);
    }

    /// <summary>Объект (или родитель) включили через SetActive(true).</summary>
    internal void HandleActivated()
    {
        if (_destroyed)
            return;
        if (!_awoken)
            RunAwake();
        else if (_enabled && !_onEnableCalled)
            CallOnEnable();
    }

    /// <summary>Объект (или родитель) выключили через SetActive(false).</summary>
    internal void HandleDeactivated()
    {
        if (_onEnableCalled)
            CallOnDisable();
        StopAllCoroutines();
    }

    internal void SendMouse(Message message)
    {
        if (_enabled && _awoken && !_destroyed)
            Send(message);
    }

    internal void SendApplicationQuit()
    {
        if (_awoken && !_destroyed)
            Send(Message.OnApplicationQuit);
    }

    private void Send(Message message)
    {
        var handler = _handlers[(int)message];
        if (handler is null)
            return;
        using var profile = Engine.CpuProfiler.Scope(this, Messages.Name(message), "Script");
        try
        {
            if (handler is Action action)
            {
                action();
            }
            else if (handler is Func<IEnumerator> routine)
            {
                var enumerator = routine();
                if (enumerator is not null && IsObjectActive)
                    StartCoroutine(enumerator);
            }
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
        }
    }

    // ---------- Корутины ----------

    /// <summary>Запустить корутину: выполнится сразу до первого yield, дальше — по кадрам.</summary>
    public Coroutine StartCoroutine(IEnumerator routine)
    {
        if (routine is null)
            throw new ArgumentNullException(nameof(routine));
        if (!IsObjectActive || _destroyed)
        {
            Debug.LogError($"Coroutine couldn't be started because the game object '{name}' is inactive!");
            return null;
        }
        var coroutine = new Coroutine(this, routine) { LastStepFrame = UnityRuntime.FrameId };
        (_coroutines ??= new List<Coroutine>()).Add(coroutine);
        coroutine.Step();
        if (coroutine.IsDone)
            _coroutines.Remove(coroutine);
        return coroutine;
    }

    /// <summary>Запустить корутину по имени метода (метод возвращает IEnumerator).</summary>
    public Coroutine StartCoroutine(string methodName) => StartCoroutine(methodName, null);

    public Coroutine StartCoroutine(string methodName, object value)
    {
        var method = FindMethod(methodName, value is null ? 0 : 1);
        if (method is null || !typeof(IEnumerator).IsAssignableFrom(method.ReturnType))
        {
            Debug.LogError($"Coroutine '{methodName}' couldn't be started: no such IEnumerator method in {GetType().Name}.");
            return null;
        }
        var routine = (IEnumerator)method.Invoke(this, value is null ? null : new[] { value });
        var coroutine = StartCoroutine(routine);
        if (coroutine is not null)
            coroutine.MethodName = methodName;
        return coroutine;
    }

    public void StopCoroutine(Coroutine routine)
    {
        if (routine is null || !ReferenceEquals(routine.Owner, this))
            return;
        routine.Stop();
        _coroutines?.Remove(routine);
    }

    public void StopCoroutine(IEnumerator routine)
    {
        if (routine is null || _coroutines is null)
            return;
        foreach (var coroutine in _coroutines.ToArray())
        {
            if (ReferenceEquals(coroutine.Routine, routine))
                StopCoroutine(coroutine);
        }
    }

    public void StopCoroutine(string methodName)
    {
        if (_coroutines is null)
            return;
        foreach (var coroutine in _coroutines.ToArray())
        {
            if (coroutine.MethodName == methodName)
                StopCoroutine(coroutine);
        }
    }

    public void StopAllCoroutines()
    {
        if (_coroutines is null)
            return;
        var running = _coroutines.ToArray();
        _coroutines.Clear();
        foreach (var coroutine in running)
            coroutine.Stop();
    }

    private void TickCoroutines()
    {
        if (_coroutines is null || _coroutines.Count == 0)
            return;
        long frame = UnityRuntime.FrameId;
        // StopCoroutine может удалить текущий/соседний элемент. Снимок не пропустит остальные.
        foreach (var coroutine in _coroutines.ToArray())
        {
            if (coroutine.IsDone || coroutine.LastStepFrame == frame)
                continue;
            coroutine.LastStepFrame = frame;
            coroutine.Step();
            if (_destroyed)
                return;
        }
        _coroutines.RemoveAll(static c => c.IsDone);
    }

    // ---------- Invoke ----------

    /// <summary>Вызвать метод по имени через time секунд.</summary>
    public void Invoke(string methodName, float time) =>
        (_invokes ??= new List<InvokeEntry>()).Add(new InvokeEntry(methodName, UnityEngine.Time.time + time, -1f));

    /// <summary>Вызвать через time секунд, потом повторять каждые repeatRate секунд.</summary>
    public void InvokeRepeating(string methodName, float time, float repeatRate)
    {
        if (repeatRate <= 0.00001f && repeatRate != 0f)
            throw new ArgumentException("Invoke repeat rate has to be larger than 0.00001F");
        (_invokes ??= new List<InvokeEntry>()).Add(new InvokeEntry(methodName, UnityEngine.Time.time + time, repeatRate));
    }

    public void CancelInvoke() => _invokes?.Clear();

    public void CancelInvoke(string methodName) => _invokes?.RemoveAll(e => e.MethodName == methodName);

    public bool IsInvoking() => _invokes is { Count: > 0 };

    public bool IsInvoking(string methodName) => _invokes?.Exists(e => e.MethodName == methodName) ?? false;

    private void TickInvokes()
    {
        if (_invokes is null || _invokes.Count == 0)
            return;
        float now = UnityEngine.Time.time;
        var due = new List<InvokeEntry>();
        foreach (var entry in _invokes)
        {
            if (now >= entry.At)
                due.Add(entry);
        }
        foreach (var entry in due)
        {
            if (entry.Repeat > 0f)
                entry.At += entry.Repeat;
            else
                _invokes.Remove(entry);
            UnityRuntime.InvokeMessage(this, entry.MethodName);
            if (_destroyed)
                return;
        }
    }

    private MethodInfo FindMethod(string name, int parameterCount)
    {
        for (var type = GetType(); type is not null && type != typeof(MonoBehaviour); type = type.BaseType)
        {
            foreach (var method in type.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            {
                if (method.Name == name && method.GetParameters().Length == parameterCount)
                    return method;
            }
        }
        return null;
    }

    private sealed class InvokeEntry
    {
        public InvokeEntry(string methodName, float at, float repeat)
        {
            MethodName = methodName;
            At = at;
            Repeat = repeat;
        }

        public string MethodName { get; }

        public float At { get; set; }

        public float Repeat { get; }
    }

    // ---------- Поиск методов Unity в классе скрипта ----------

    internal enum Message
    {
        Awake,
        OnEnable,
        Start,
        Update,
        FixedUpdate,
        LateUpdate,
        OnDisable,
        OnDestroy,
        OnMouseDown,
        OnMouseUp,
        OnMouseUpAsButton,
        OnMouseEnter,
        OnMouseExit,
        OnMouseOver,
        OnMouseDrag,
        OnApplicationQuit,
        Count,
    }

    internal static class Messages
    {
        private static readonly Dictionary<Type, MethodInfo[]> s_cache = new();
        private static readonly string[] s_names = Enum.GetNames(typeof(Message));
        internal static string Name(Message message) => s_names[(int)message];

        /// <summary>Забыть найденные методы (редактор перезагружает скрипты).</summary>
        public static void Clear() => s_cache.Clear();

        public static Delegate[] Bind(MonoBehaviour target)
        {
            var methods = Get(target.GetType());
            var handlers = new Delegate[(int)Message.Count];
            for (int i = 0; i < handlers.Length; i++)
            {
                var method = methods[i];
                if (method is null)
                    continue;
                handlers[i] = method.ReturnType == typeof(void)
                    ? method.CreateDelegate<Action>(target)
                    : method.CreateDelegate<Func<IEnumerator>>(target);
            }
            return handlers;
        }

        private static MethodInfo[] Get(Type type)
        {
            if (s_cache.TryGetValue(type, out var methods))
                return methods;
            methods = new MethodInfo[(int)Message.Count];
            for (int i = 0; i < methods.Length; i++)
                methods[i] = Find(type, s_names[i]);
            s_cache[type] = methods;
            return methods;
        }

        private static MethodInfo Find(Type type, string name)
        {
            for (var t = type; t is not null && t != typeof(MonoBehaviour); t = t.BaseType)
            {
                var method = t.GetMethod(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly,
                    binder: null, types: Type.EmptyTypes, modifiers: null);
                if (method is null || method.IsAbstract || method.ContainsGenericParameters)
                    continue;
                if (method.ReturnType == typeof(void) || method.ReturnType == typeof(IEnumerator))
                    return method;
            }
            return null;
        }
    }
}
