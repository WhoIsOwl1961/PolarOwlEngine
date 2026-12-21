using System;

namespace UnityEngine;

/// <summary>Когда вызвать метод с [RuntimeInitializeOnLoadMethod].</summary>
public enum RuntimeInitializeLoadType
{
    /// <summary>После загрузки первой сцены игры (по умолчанию).</summary>
    AfterSceneLoad = 0,

    /// <summary>До загрузки первой сцены.</summary>
    BeforeSceneLoad = 1,

    AfterAssembliesLoaded = 2,
    BeforeSplashScreen = 3,
    SubsystemRegistration = 4,
}

/// <summary>
/// Статический метод без параметров, помеченный этим атрибутом, вызывается сам при старте игры:
/// [RuntimeInitializeOnLoadMethod] static void Init() { ... }
/// </summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
public sealed class RuntimeInitializeOnLoadMethodAttribute : Attribute
{
    public RuntimeInitializeOnLoadMethodAttribute()
        : this(RuntimeInitializeLoadType.AfterSceneLoad)
    {
    }

    public RuntimeInitializeOnLoadMethodAttribute(RuntimeInitializeLoadType loadType) => this.loadType = loadType;

    public RuntimeInitializeLoadType loadType { get; }
}

/// <summary>При AddComponent сначала добавить на объект эти компоненты (если их ещё нет).</summary>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = true)]
public sealed class RequireComponent : Attribute
{
    public Type m_Type0;
    public Type m_Type1;
    public Type m_Type2;

    public RequireComponent(Type requiredComponent) => m_Type0 = requiredComponent;

    public RequireComponent(Type requiredComponent, Type requiredComponent2)
    {
        m_Type0 = requiredComponent;
        m_Type1 = requiredComponent2;
    }

    public RequireComponent(Type requiredComponent, Type requiredComponent2, Type requiredComponent3)
    {
        m_Type0 = requiredComponent;
        m_Type1 = requiredComponent2;
        m_Type2 = requiredComponent3;
    }
}

// Атрибуты инспектора Unity. Здесь они ничего не делают — нужны, чтобы перенесённый код компилировался.

[AttributeUsage(AttributeTargets.Field)]
public sealed class SerializeField : Attribute
{
}

[AttributeUsage(AttributeTargets.Field)]
public sealed class SerializeReference : Attribute
{
}

[AttributeUsage(AttributeTargets.Field)]
public sealed class HideInInspector : Attribute
{
}

[AttributeUsage(AttributeTargets.Field, AllowMultiple = true)]
public sealed class HeaderAttribute : Attribute
{
    public HeaderAttribute(string header) => this.header = header;

    public string header { get; }
}

[AttributeUsage(AttributeTargets.Field, AllowMultiple = true)]
public sealed class SpaceAttribute : Attribute
{
    public SpaceAttribute()
        : this(8f)
    {
    }

    public SpaceAttribute(float height) => this.height = height;

    public float height { get; }
}

[AttributeUsage(AttributeTargets.Field | AttributeTargets.Property | AttributeTargets.Method)]
public sealed class TooltipAttribute : Attribute
{
    public TooltipAttribute(string tooltip) => this.tooltip = tooltip;

    public string tooltip { get; }
}

[AttributeUsage(AttributeTargets.Field)]
public sealed class RangeAttribute : Attribute
{
    public RangeAttribute(float min, float max)
    {
        this.min = min;
        this.max = max;
    }

    public float min { get; }

    public float max { get; }
}

[AttributeUsage(AttributeTargets.Field)]
public sealed class MinAttribute : Attribute
{
    public MinAttribute(float min) => this.min = min;

    public float min { get; }
}

[AttributeUsage(AttributeTargets.Field)]
public sealed class TextAreaAttribute : Attribute
{
    public TextAreaAttribute()
    {
    }

    public TextAreaAttribute(int minLines, int maxLines)
    {
    }
}

[AttributeUsage(AttributeTargets.Field)]
public sealed class MultilineAttribute : Attribute
{
    public MultilineAttribute()
    {
    }

    public MultilineAttribute(int lines)
    {
    }
}

[AttributeUsage(AttributeTargets.Field)]
public sealed class ColorUsageAttribute : Attribute
{
    public ColorUsageAttribute(bool showAlpha)
    {
    }

    public ColorUsageAttribute(bool showAlpha, bool hdr)
    {
    }
}

[AttributeUsage(AttributeTargets.Class)]
public sealed class DisallowMultipleComponent : Attribute
{
}

[AttributeUsage(AttributeTargets.Class)]
public sealed class ExecuteInEditMode : Attribute
{
}

[AttributeUsage(AttributeTargets.Class)]
public sealed class ExecuteAlways : Attribute
{
}

[AttributeUsage(AttributeTargets.Class)]
public sealed class SelectionBaseAttribute : Attribute
{
}

[AttributeUsage(AttributeTargets.Class)]
public sealed class DefaultExecutionOrder : Attribute
{
    public DefaultExecutionOrder(int order) => this.order = order;

    public int order { get; }
}

[AttributeUsage(AttributeTargets.Class)]
public sealed class AddComponentMenu : Attribute
{
    public AddComponentMenu(string menuName)
    {
    }

    public AddComponentMenu(string menuName, int order)
    {
    }
}

[AttributeUsage(AttributeTargets.Class)]
public sealed class CreateAssetMenuAttribute : Attribute
{
    public string menuName { get; set; }

    public string fileName { get; set; }

    public int order { get; set; }
}

[AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
public sealed class ContextMenu : Attribute
{
    public ContextMenu(string itemName)
    {
    }
}

[AttributeUsage(AttributeTargets.Field)]
public sealed class ContextMenuItemAttribute : Attribute
{
    public ContextMenuItemAttribute(string name, string function)
    {
    }
}
