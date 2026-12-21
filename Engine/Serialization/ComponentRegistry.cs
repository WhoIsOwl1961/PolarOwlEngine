using System.Collections.Concurrent;
using System.Numerics;
using System.Reflection;
using System.Runtime.Loader;
using Engine.Audio;
using Engine.Graphics;
using Engine.Scenes;

namespace Engine.Serialization;

/// <summary>Не сохранять свойство в сцену и не показывать в редакторе.</summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class DontSaveAttribute : Attribute
{
}

/// <summary>
/// Компонент сам сохраняет то, что не лежит в обычных свойствах (список анимаций, клетки карты).
/// Вызывается вдобавок к сохранению свойств.
/// </summary>
public interface ICustomSerialization
{
    /// <summary>Дописать свои данные в data.</summary>
    void SaveData(System.Text.Json.Nodes.JsonObject data);

    /// <summary>Прочитать свои данные (до AddComponent, то есть до Awake).</summary>
    void LoadData(System.Text.Json.Nodes.JsonObject data);
}

/// <summary>Сохраняемое свойство компонента.</summary>
public sealed class ComponentProperty
{
    internal ComponentProperty(PropertyInfo info)
    {
        Info = info;
        Name = info.Name;
        Type = info.PropertyType;
    }

    public PropertyInfo Info { get; }

    public string Name { get; }

    public Type Type { get; }

    public object? GetValue(Component component) => Info.GetValue(component);

    public void SetValue(Component component, object? value) => Info.SetValue(component, value);
}

/// <summary>
/// Все типы компонентов игры и движка и их сохраняемые свойства.
/// Сохраняются публичные свойства с публичными get и set поддерживаемых типов
/// (числа, bool, string, enum, Vector2, Color, RectInt, RectF, ресурсы, ссылки на объекты).
/// </summary>
public static class ComponentRegistry
{
    private static readonly ConcurrentDictionary<Type, IReadOnlyList<ComponentProperty>> s_properties = new();
    private static readonly ConcurrentDictionary<Type, Component?> s_defaults = new();
    private static IReadOnlyList<Type>? s_types;
    private static Assembly? s_scriptAssembly;

    /// <summary>
    /// Редактор: сборка со скриптами проекта. После каждой компиляции подгружается новая,
    /// а старые (выгружаемые) больше не попадают в список компонентов.
    /// </summary>
    internal static void SetScriptAssembly(Assembly? assembly)
    {
        s_scriptAssembly = assembly;
        Reset();
    }

    /// <summary>Сбросить все кэши типов и свойств.</summary>
    internal static void Reset()
    {
        s_types = null;
        s_properties.Clear();
        s_defaults.Clear();
        ComponentHooks.Clear();
    }

    /// <summary>Все компоненты, которые можно создать (есть конструктор без параметров), по алфавиту.</summary>
    public static IReadOnlyList<Type> ComponentTypes => s_types ??= FindComponentTypes();

    /// <summary>Тип компонента по имени (полному или короткому).</summary>
    public static Type? FindType(string name)
    {
        foreach (var type in ComponentTypes)
        {
            if (type.FullName == name)
                return type;
        }
        foreach (var type in ComponentTypes)
        {
            if (type.Name == name)
                return type;
        }
        return null;
    }

    public static IReadOnlyList<ComponentProperty> GetProperties(Type componentType) =>
        s_properties.GetOrAdd(componentType, static type =>
            type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Where(p => p.DeclaringType != typeof(Component)
                    && p.CanRead && p.GetMethod is { IsPublic: true }
                    && p.CanWrite && p.SetMethod is { IsPublic: true }
                    && p.GetIndexParameters().Length == 0
                    && p.GetCustomAttribute<DontSaveAttribute>() is null
                    && IsSupported(p.PropertyType))
                .OrderBy(p => p.MetadataToken)
                .Select(p => new ComponentProperty(p))
                .ToArray());

    /// <summary>Компонент «как после new» — чтобы не сохранять значения по умолчанию.</summary>
    internal static Component? GetDefaultInstance(Type type) =>
        s_defaults.GetOrAdd(type, static t =>
        {
            try
            {
                return (Component?)Activator.CreateInstance(t);
            }
            catch (Exception)
            {
                return null;
            }
        });

    public static bool IsSupported(Type type)
    {
        var underlying = Nullable.GetUnderlyingType(type) ?? type;
        return underlying == typeof(bool) || underlying == typeof(int) || underlying == typeof(float)
            || underlying == typeof(double) || underlying == typeof(string) || underlying.IsEnum
            || underlying == typeof(Vector2) || underlying == typeof(Vector3) || underlying == typeof(Color)
            || underlying == typeof(RectInt) || underlying == typeof(RectF)
            || IsAssetType(underlying) || IsReferenceType(underlying);
    }

    /// <summary>Ресурсы: в файле хранится ключ (путь), а не сами данные.</summary>
    public static bool IsAssetType(Type type) =>
        type == typeof(Texture) || type == typeof(Font) || type == typeof(SpriteSheet) || type == typeof(SoundEffect);

    /// <summary>Ссылки на другие объекты сцены: в файле хранится номер объекта.</summary>
    public static bool IsReferenceType(Type type) => type == typeof(Transform) || type == typeof(GameObject);

    private static IReadOnlyList<Type> FindComponentTypes()
    {
        var result = new List<Type>();
        foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            string? name = assembly.GetName().Name;
            if (assembly.IsDynamic || name is null || name.StartsWith("System", StringComparison.Ordinal)
                || name.StartsWith("Microsoft", StringComparison.Ordinal) || name.StartsWith("Brutal", StringComparison.Ordinal)
                // Встроенные компоненты слоя Unity (SpriteRenderer, Camera...) создаются кодом, а не в редакторе,
                // и их имена совпадают с компонентами движка.
                || name == "Engine.UnityCompat")
                continue;
            // Старые версии скриптов, которые редактор уже заменил, — пропускаем.
            if (!ReferenceEquals(assembly, s_scriptAssembly) && AssemblyLoadContext.GetLoadContext(assembly) is { IsCollectible: true })
                continue;
            Type[] types;
            try
            {
                types = assembly.GetTypes();
            }
            catch (ReflectionTypeLoadException exception)
            {
                types = exception.Types.OfType<Type>().ToArray();
            }
            foreach (var type in types)
            {
                if (type.IsSubclassOf(typeof(Component)) && !type.IsAbstract && !type.IsGenericTypeDefinition
                    && type.GetConstructor(Type.EmptyTypes) is { IsPublic: true })
                    result.Add(type);
            }
        }
        return result.OrderBy(t => t.Name, StringComparer.OrdinalIgnoreCase).ToArray();
    }
}
