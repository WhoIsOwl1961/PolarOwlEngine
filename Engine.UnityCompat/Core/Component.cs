using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Engine.Serialization;
using EngineComponent = Engine.Scenes.Component;
using EngineGameObject = Engine.Scenes.GameObject;
using EngineTransform = Engine.Scenes.Transform;

namespace UnityEngine;

/// <summary>
/// Компонент в стиле Unity. Это настоящий компонент движка (Engine.Scenes.Component),
/// поэтому его можно вешать и на объекты, созданные API движка.
/// Свойства gameObject, transform, name, tag и методы GetComponent — как в Unity.
/// </summary>
public abstract class Component : EngineComponent
{
    /// <summary>Объект движка, к которому прикреплён компонент.</summary>
    internal EngineGameObject NativeGameObject => Owner;

    /// <summary>Transform движка (null, если компонент снят с объекта).</summary>
    internal EngineTransform NativeTransform => Owner?.Transform;

    /// <summary>Компонент на объекте, и объект не удалён.</summary>
    internal bool IsAlive => Owner is { IsDestroyed: false };

    /// <summary>Объект, к которому прикреплён компонент.</summary>
    public GameObject gameObject => GameObject.Wrap(Owner);

    /// <summary>Transform объекта.</summary>
    public Transform transform => Owner is null ? null : GameObject.Wrap(Owner).transform;

    /// <summary>То же, что gameObject (имя движка, но тип Unity: работает GameObject.Find(...)).</summary>
    public new GameObject GameObject => gameObject;

    /// <summary>То же, что transform.</summary>
    public new Transform Transform => transform;

    /// <summary>Закрывает время движка: внутри компонента Time.deltaTime — это UnityEngine.Time.</summary>
    protected new Time Time => null;

    [DontSave]
    public string name
    {
        get => Owner?.Name ?? "";
        set
        {
            if (Owner is not null)
                Owner.Name = value;
        }
    }

    [DontSave]
    public string tag
    {
        get => gameObject?.tag ?? "Untagged";
        set
        {
            if (Owner is not null)
                gameObject.tag = value;
        }
    }

    public bool CompareTag(string tag) => gameObject is { } go && go.CompareTag(tag);

    public int GetInstanceID() => RuntimeHelpers.GetHashCode(this);

    // ---------- Поиск компонентов ----------

    public new T GetComponent<T>() => Owner is null ? default : GameObject.Wrap(Owner).GetComponent<T>();

    public Component GetComponent(Type type) => Owner is null ? null : GameObject.Wrap(Owner).GetComponent(type) as Component;

    public bool TryGetComponent<T>(out T component)
    {
        component = GetComponent<T>();
        return component is not null;
    }

    public T[] GetComponents<T>() => Owner is null ? Array.Empty<T>() : GameObject.Wrap(Owner).GetComponents<T>();

    public void GetComponents<T>(List<T> results) => GameObject.Wrap(Owner)?.GetComponents(results);

    public T GetComponentInChildren<T>(bool includeInactive = false) =>
        Owner is null ? default : GameObject.Wrap(Owner).GetComponentInChildren<T>(includeInactive);

    public T[] GetComponentsInChildren<T>(bool includeInactive = false) =>
        Owner is null ? Array.Empty<T>() : GameObject.Wrap(Owner).GetComponentsInChildren<T>(includeInactive);

    public T GetComponentInParent<T>(bool includeInactive = false) =>
        Owner is null ? default : GameObject.Wrap(Owner).GetComponentInParent<T>(includeInactive);

    public T[] GetComponentsInParent<T>(bool includeInactive = false) =>
        Owner is null ? Array.Empty<T>() : GameObject.Wrap(Owner).GetComponentsInParent<T>(includeInactive);

    public void SendMessage(string methodName, object value = null) => gameObject?.SendMessage(methodName, value);

    // ---------- Статические методы Unity.Object (компоненты движка не наследуют UnityEngine.Object) ----------

    public static void Destroy(Object obj, float t = 0f) => UnityRuntime.Destroy(obj, t);

    public static void Destroy(Component obj, float t = 0f) => UnityRuntime.Destroy(obj, t);

    public static void DestroyImmediate(Object obj, bool allowDestroyingAssets = false) => UnityRuntime.Destroy(obj, 0f);

    public static void DestroyImmediate(Component obj, bool allowDestroyingAssets = false) => UnityRuntime.Destroy(obj, 0f);

    public static void DontDestroyOnLoad(object target) => UnityRuntime.WarnDontDestroyOnLoad();

    public static T Instantiate<T>(T original) where T : class =>
        UnityRuntime.Instantiate(original, null, false, null, null);

    public static T Instantiate<T>(T original, Transform parent) where T : class =>
        UnityRuntime.Instantiate(original, parent, false, null, null);

    public static T Instantiate<T>(T original, Transform parent, bool worldPositionStays) where T : class =>
        UnityRuntime.Instantiate(original, parent, worldPositionStays, null, null);

    public static T Instantiate<T>(T original, Vector3 position, Quaternion rotation) where T : class =>
        UnityRuntime.Instantiate(original, null, true, position, rotation);

    public static T Instantiate<T>(T original, Vector3 position, Quaternion rotation, Transform parent) where T : class =>
        UnityRuntime.Instantiate(original, parent, true, position, rotation);

    public static T FindObjectOfType<T>() where T : class => UnityRuntime.FindObjectOfType<T>(false);

    public static T FindFirstObjectByType<T>() where T : class => UnityRuntime.FindObjectOfType<T>(false);

    public static T FindAnyObjectByType<T>() where T : class => UnityRuntime.FindObjectOfType<T>(false);

    public static T[] FindObjectsOfType<T>() where T : class => UnityRuntime.FindObjectsOfType<T>(false).ToArray();

    public static T[] FindObjectsByType<T>(FindObjectsSortMode sortMode) where T : class =>
        UnityRuntime.FindObjectsOfType<T>(false).ToArray();

    // ---------- Сравнение с null, как в Unity ----------

    public static bool operator ==(Component x, Component y) => UnityRuntime.SameComponent(x, y);

    public static bool operator !=(Component x, Component y) => !UnityRuntime.SameComponent(x, y);

    public static implicit operator bool(Component exists) => exists is not null && exists.IsAlive;

    public override bool Equals(object other) => base.Equals(other);

    public override int GetHashCode() => base.GetHashCode();

    public override string ToString() => $"{name} ({GetType().Name})";
}

/// <summary>Компонент, который можно включать и выключать (enabled).</summary>
public abstract class Behaviour : Component
{
    /// <summary>Включён ли компонент.</summary>
    [DontSave]
    public bool enabled
    {
        get => GetEnabledState();
        set => SetEnabledState(value);
    }

    /// <summary>Включён и объект активен.</summary>
    public bool isActiveAndEnabled => enabled && IsAlive && Owner.IsActiveInHierarchy;

    internal virtual bool GetEnabledState() => Enabled;

    internal virtual void SetEnabledState(bool value) => Enabled = value;
}
