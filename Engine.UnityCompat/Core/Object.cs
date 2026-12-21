using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace UnityEngine;

/// <summary>Как искать объекты в FindObjectsByType.</summary>
public enum FindObjectsSortMode
{
    None,
    InstanceID,
}

/// <summary>Искать ли среди выключенных объектов.</summary>
public enum FindObjectsInactive
{
    Exclude,
    Include,
}

/// <summary>
/// Основа объектов Unity: GameObject, Transform, Sprite, Texture2D, AudioClip.
/// Удалённый объект равен null (obj == null, if (obj) ...), как в Unity.
/// Компоненты (MonoBehaviour, SpriteRenderer...) — это компоненты движка; у них те же операторы и статические методы.
/// </summary>
public class Object
{
    private string _name;

    public virtual string name
    {
        get => _name ?? "";
        set => _name = value;
    }

    /// <summary>Ресурс освобождён через Destroy.</summary>
    internal bool AssetDestroyed { get; private set; }

    /// <summary>Жив ли объект (не удалён).</summary>
    internal virtual bool IsAlive => !AssetDestroyed;

    public int GetInstanceID() => RuntimeHelpers.GetHashCode(this);

    public override string ToString() => $"{name} ({GetType().Name})";

    public override bool Equals(object other) => base.Equals(other);

    public override int GetHashCode() => base.GetHashCode();

    public static bool operator ==(Object x, Object y) => UnityRuntime.SameObject(x, y);

    public static bool operator !=(Object x, Object y) => !UnityRuntime.SameObject(x, y);

    public static implicit operator bool(Object exists) => exists is not null && exists.IsAlive;

    /// <summary>Destroy для ресурса (текстура, спрайт, звук): освободить и считать равным null.</summary>
    internal void DestroyAsset()
    {
        if (AssetDestroyed)
            return;
        AssetDestroyed = true;
        ReleaseAsset();
    }

    /// <summary>Освободить данные ресурса (текстуру в видеопамяти и т. п.).</summary>
    internal virtual void ReleaseAsset()
    {
    }

    /// <summary>Instantiate для ресурса: поверхностная копия.</summary>
    internal virtual Object CloneAsset() => (Object)MemberwiseClone();

    // ---------- Статические методы Unity ----------

    /// <summary>Удалить объект (через t секунд). GameObject пропадёт в конце кадра вместе с детьми.</summary>
    public static void Destroy(Object obj, float t = 0f) => UnityRuntime.Destroy(obj, t);

    /// <summary>Удалить компонент (через t секунд).</summary>
    public static void Destroy(Component obj, float t = 0f) => UnityRuntime.Destroy(obj, t);

    public static void DestroyImmediate(Object obj, bool allowDestroyingAssets = false) => UnityRuntime.Destroy(obj, 0f);

    public static void DestroyImmediate(Component obj, bool allowDestroyingAssets = false) => UnityRuntime.Destroy(obj, 0f);

    /// <summary>Объекты не переносятся между сценами движка: метод только предупреждает.</summary>
    public static void DontDestroyOnLoad(object target) => UnityRuntime.WarnDontDestroyOnLoad();

    /// <summary>Копия объекта или компонента (вместе с детьми и компонентами).</summary>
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

    public static T FindObjectOfType<T>(bool includeInactive) where T : class => UnityRuntime.FindObjectOfType<T>(includeInactive);

    public static T FindFirstObjectByType<T>() where T : class => UnityRuntime.FindObjectOfType<T>(false);

    public static T FindAnyObjectByType<T>() where T : class => UnityRuntime.FindObjectOfType<T>(false);

    public static T[] FindObjectsOfType<T>() where T : class => UnityRuntime.FindObjectsOfType<T>(false).ToArray();

    public static T[] FindObjectsOfType<T>(bool includeInactive) where T : class =>
        UnityRuntime.FindObjectsOfType<T>(includeInactive).ToArray();

    public static T[] FindObjectsByType<T>(FindObjectsSortMode sortMode) where T : class =>
        UnityRuntime.FindObjectsOfType<T>(false).ToArray();

    public static T[] FindObjectsByType<T>(FindObjectsInactive findObjectsInactive, FindObjectsSortMode sortMode) where T : class =>
        UnityRuntime.FindObjectsOfType<T>(findObjectsInactive == FindObjectsInactive.Include).ToArray();
}

/// <summary>Объект-данные (настройки, таблицы). Создаётся через ScriptableObject.CreateInstance&lt;T&gt;().</summary>
public class ScriptableObject : Object
{
    public static T CreateInstance<T>() where T : ScriptableObject => (T)CreateInstance(typeof(T));

    public static ScriptableObject CreateInstance(Type type)
    {
        var instance = (ScriptableObject)Activator.CreateInstance(type, nonPublic: true);
        instance.name = type.Name;
        UnityRuntime.InvokeMessage(instance, "Awake");
        UnityRuntime.InvokeMessage(instance, "OnEnable");
        return instance;
    }
}

/// <summary>Текст из Resources (.txt, .json, .xml, .csv, .bytes).</summary>
public sealed class TextAsset : Object
{
    private readonly byte[] _bytes;

    public TextAsset(string text)
    {
        text ??= "";
        this.text = text;
        _bytes = System.Text.Encoding.UTF8.GetBytes(text);
    }

    internal TextAsset(string name, byte[] bytes)
    {
        this.name = name;
        _bytes = bytes;
        text = System.Text.Encoding.UTF8.GetString(bytes).TrimStart('﻿');
    }

    public string text { get; }

    public byte[] bytes => (byte[])_bytes.Clone();

    public long dataSize => _bytes.Length;

    public override string ToString() => text;
}
