using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using EngineComponent = Engine.Scenes.Component;
using EngineGameObject = Engine.Scenes.GameObject;

namespace UnityEngine;

/// <summary>
/// Объект сцены в стиле Unity: new GameObject("Имя"), AddComponent, GetComponent, SetActive.
/// Это обёртка над объектом движка (Engine.Scenes.GameObject): у каждого объекта движка ровно одна обёртка.
/// </summary>
public sealed class GameObject : Object
{
    private static readonly ConditionalWeakTable<EngineGameObject, GameObject> s_wrappers = new();

    private Transform _transform;

    /// <summary>Новый объект в текущей сцене.</summary>
    public GameObject()
        : this("New Game Object")
    {
    }

    /// <summary>Новый объект в текущей сцене.</summary>
    public GameObject(string name)
    {
        var scene = UnityRuntime.RequireScene();
        Native = scene.CreateGameObject(string.IsNullOrEmpty(name) ? "New Game Object" : name);
        s_wrappers.AddOrUpdate(Native, this);
    }

    /// <summary>Новый объект с компонентами.</summary>
    public GameObject(string name, params Type[] components)
        : this(name)
    {
        foreach (var type in components)
            AddComponent(type);
    }

    private GameObject(EngineGameObject native) => Native = native;

    /// <summary>Объект движка под обёрткой.</summary>
    public EngineGameObject Native { get; }

    internal override bool IsAlive => !Native.IsDestroyed;

    /// <summary>Обёртка для объекта движка (создаётся один раз).</summary>
    public static GameObject Wrap(EngineGameObject native) =>
        native is null ? null : s_wrappers.GetValue(native, static n => new GameObject(n));

    public override string name
    {
        get => Native.Name;
        set => Native.Name = value ?? "";
    }

    public Transform transform => _transform ??= new Transform(this);

    /// <summary>Сделать Transform объекта RectTransform (элемент интерфейса), как AddComponent&lt;RectTransform&gt; в Unity.</summary>
    internal RectTransform EnsureRectTransform()
    {
        if (_transform is RectTransform rect)
            return rect;
        var old = transform;
        rect = new RectTransform(this, old);
        _transform = rect;
        return rect;
    }

    public GameObject gameObject => this;

    public string tag
    {
        get => string.IsNullOrEmpty(Native.Tag) ? "Untagged" : Native.Tag;
        set => Native.Tag = value == "Untagged" ? "" : value ?? "";
    }

    /// <summary>Слой Unity (для масок камер и физики). Здесь только хранится.</summary>
    public int layer { get; set; }

    public bool isStatic { get; set; }

    /// <summary>Включён ли сам объект.</summary>
    public bool activeSelf => Native.IsActive;

    /// <summary>Включён ли объект с учётом родителей.</summary>
    public bool activeInHierarchy => Native.IsActiveInHierarchy;

    public bool CompareTag(string tag) => this.tag == tag;

    /// <summary>
    /// Включить/выключить объект. Выключение вызывает OnDisable и останавливает корутины
    /// у всех MonoBehaviour объекта и его детей; включение — OnEnable (и Awake, если его ещё не было).
    /// </summary>
    public void SetActive(bool value)
    {
        if (Native.IsActive == value || Native.IsDestroyed)
            return;
        var behaviours = new List<MonoBehaviour>();
        CollectBehaviours(Native, behaviours);
        var before = new bool[behaviours.Count];
        for (int i = 0; i < behaviours.Count; i++)
            before[i] = behaviours[i].IsActiveForMessages;

        Native.IsActive = value;

        for (int i = 0; i < behaviours.Count; i++)
        {
            var behaviour = behaviours[i];
            bool now = behaviour.IsActiveForMessages;
            if (before[i] && !now)
                behaviour.HandleDeactivated();
            else if (!before[i] && now)
                behaviour.HandleActivated();
        }
    }

    // ---------- Компоненты ----------

    /// <summary>Добавить компонент: gameObject.AddComponent&lt;SpriteRenderer&gt;().</summary>
    public T AddComponent<T>() where T : class
    {
        if (typeof(T) == typeof(RectTransform))
            return (T)(object)EnsureRectTransform();
        return (T)(object)AddComponent(typeof(T));
    }

    /// <summary>Добавить компонент по типу. Для RectTransform возвращает null (Transform объекта превращается в RectTransform).</summary>
    public EngineComponent AddComponent(Type componentType)
    {
        if (componentType is null)
            throw new ArgumentNullException(nameof(componentType));
        if (componentType == typeof(RectTransform))
        {
            EnsureRectTransform();
            return null;
        }
        if (componentType == typeof(Transform))
            throw new InvalidOperationException("Transform у объекта уже есть.");
        if (!typeof(EngineComponent).IsAssignableFrom(componentType) || componentType.IsAbstract)
            throw new ArgumentException($"{componentType.Name} нельзя добавить как компонент.");

        foreach (var require in componentType.GetCustomAttributes<RequireComponent>(inherit: true))
        {
            foreach (var needed in new[] { require.m_Type0, require.m_Type1, require.m_Type2 })
            {
                if (needed is null || needed == typeof(Transform) || needed.IsAbstract)
                    continue;
                if (needed == typeof(RectTransform))
                    EnsureRectTransform();
                else if (GetComponent(needed) is null)
                    AddComponent(needed);
            }
        }

        var component = (EngineComponent)Activator.CreateInstance(componentType, nonPublic: true);
        Native.AddComponent(component);
        return component;
    }

    public T GetComponent<T>()
    {
        if (typeof(Transform).IsAssignableFrom(typeof(T)))
            return transform is T own ? own : default;
        var components = Native.Components;
        for (int i = 0; i < components.Count; i++)
        {
            if (components[i] is T match)
                return match;
        }
        return default;
    }

    public object GetComponent(Type type)
    {
        if (typeof(Transform).IsAssignableFrom(type))
            return type.IsInstanceOfType(transform) ? transform : null;
        var components = Native.Components;
        for (int i = 0; i < components.Count; i++)
        {
            if (type.IsInstanceOfType(components[i]))
                return components[i];
        }
        return null;
    }

    /// <summary>Компонент по имени типа (как в Unity: GetComponent("Player")).</summary>
    public object GetComponent(string type)
    {
        var components = Native.Components;
        for (int i = 0; i < components.Count; i++)
        {
            if (components[i].GetType().Name == type)
                return components[i];
        }
        return null;
    }

    public bool TryGetComponent<T>(out T component)
    {
        component = GetComponent<T>();
        return component is not null;
    }

    public T[] GetComponents<T>()
    {
        var results = new List<T>();
        GetComponents(results);
        return results.ToArray();
    }

    public void GetComponents<T>(List<T> results)
    {
        if (transform is T own)
            results.Add(own);
        var components = Native.Components;
        for (int i = 0; i < components.Count; i++)
        {
            if (components[i] is T match)
                results.Add(match);
        }
    }

    public T GetComponentInChildren<T>(bool includeInactive = false) => FindInChildren<T>(this, includeInactive);

    public T[] GetComponentsInChildren<T>(bool includeInactive = false)
    {
        var results = new List<T>();
        CollectInChildren(this, includeInactive, results);
        return results.ToArray();
    }

    public T GetComponentInParent<T>(bool includeInactive = false)
    {
        for (var t = Native.Transform; t is not null; t = t.Parent)
        {
            var go = Wrap(t.GameObject);
            if (!includeInactive && !go.activeInHierarchy)
                continue;
            var found = go.GetComponent<T>();
            if (found is not null)
                return found;
        }
        return default;
    }

    public T[] GetComponentsInParent<T>(bool includeInactive = false)
    {
        var results = new List<T>();
        for (var t = Native.Transform; t is not null; t = t.Parent)
        {
            var go = Wrap(t.GameObject);
            if (includeInactive || go.activeInHierarchy)
                go.GetComponents(results);
        }
        return results.ToArray();
    }

    /// <summary>Вызвать метод с таким именем у всех MonoBehaviour объекта.</summary>
    public void SendMessage(string methodName, object value = null)
    {
        var components = Native.Components;
        for (int i = 0; i < components.Count; i++)
        {
            if (components[i] is MonoBehaviour behaviour)
                UnityRuntime.InvokeMessage(behaviour, methodName, value);
        }
    }

    /// <summary>Вызвать метод у всех MonoBehaviour объекта и его детей.</summary>
    public void BroadcastMessage(string methodName, object value = null)
    {
        SendMessage(methodName, value);
        foreach (Transform child in transform)
            child.gameObject.BroadcastMessage(methodName, value);
    }

    // ---------- Поиск объектов ----------

    /// <summary>Активный объект с таким именем в текущей сцене (или путь «Родитель/Ребёнок»).</summary>
    public static GameObject Find(string name)
    {
        var scene = UnityRuntime.CurrentScene;
        if (scene is null || string.IsNullOrEmpty(name))
            return null;
        string[] path = name.Trim('/').Split('/');
        var objects = scene.Objects;
        for (int i = 0; i < objects.Count; i++)
        {
            var candidate = objects[i];
            if (candidate.IsDestroyed || !candidate.IsActiveInHierarchy || candidate.Name != path[^1])
                continue;
            if (MatchesPath(candidate, path, name.StartsWith('/')))
                return Wrap(candidate);
        }
        return null;
    }

    public static GameObject FindWithTag(string tag) => FindGameObjectWithTag(tag);

    public static GameObject FindGameObjectWithTag(string tag)
    {
        var scene = UnityRuntime.CurrentScene;
        if (scene is null)
            return null;
        var objects = scene.Objects;
        for (int i = 0; i < objects.Count; i++)
        {
            var go = Wrap(objects[i]);
            if (go.IsAlive && go.activeInHierarchy && go.tag == tag)
                return go;
        }
        return null;
    }

    public static GameObject[] FindGameObjectsWithTag(string tag)
    {
        var results = new List<GameObject>();
        var scene = UnityRuntime.CurrentScene;
        if (scene is null)
            return results.ToArray();
        var objects = scene.Objects;
        for (int i = 0; i < objects.Count; i++)
        {
            var go = Wrap(objects[i]);
            if (go.IsAlive && go.activeInHierarchy && go.tag == tag)
                results.Add(go);
        }
        return results.ToArray();
    }

    // ---------- Внутреннее ----------

    internal static void CollectBehaviours(EngineGameObject root, List<MonoBehaviour> into)
    {
        var components = root.Components;
        for (int i = 0; i < components.Count; i++)
        {
            if (components[i] is MonoBehaviour behaviour)
                into.Add(behaviour);
        }
        var children = root.Transform.Children;
        for (int i = 0; i < children.Count; i++)
            CollectBehaviours(children[i].GameObject, into);
    }

    private static bool MatchesPath(EngineGameObject candidate, string[] path, bool fromRoot)
    {
        var current = candidate.Transform;
        for (int i = path.Length - 1; i >= 0; i--)
        {
            if (current is null || current.GameObject.Name != path[i])
                return false;
            current = current.Parent;
        }
        return !fromRoot || current is null;
    }

    private static T FindInChildren<T>(GameObject go, bool includeInactive)
    {
        if (!includeInactive && !go.activeInHierarchy)
            return default;
        var own = go.GetComponent<T>();
        if (own is not null)
            return own;
        var children = go.Native.Transform.Children;
        for (int i = 0; i < children.Count; i++)
        {
            var found = FindInChildren<T>(Wrap(children[i].GameObject), includeInactive);
            if (found is not null)
                return found;
        }
        return default;
    }

    private static void CollectInChildren<T>(GameObject go, bool includeInactive, List<T> results)
    {
        if (!includeInactive && !go.activeInHierarchy)
            return;
        go.GetComponents(results);
        var children = go.Native.Transform.Children;
        for (int i = 0; i < children.Count; i++)
            CollectInChildren(Wrap(children[i].GameObject), includeInactive, results);
    }
}
