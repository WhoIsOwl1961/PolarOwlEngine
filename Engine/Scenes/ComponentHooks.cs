using System.Reflection;

namespace Engine.Scenes;

/// <summary>
/// Какие методы компонент переопределил (FixedUpdate, Update, LateUpdate).
/// Движок вызывает только их — как Unity: пустые методы не стоят ничего.
/// Определяется один раз на тип компонента.
/// </summary>
internal static class ComponentHooks
{
    [Flags]
    public enum Hooks
    {
        None = 0,
        FixedUpdate = 1,
        Update = 2,
        LateUpdate = 4,
    }

    private static readonly Dictionary<Type, Hooks> Cache = new();

    /// <summary>Забыть всё (редактор перезагрузил скрипты — старые типы больше не нужны).</summary>
    public static void Clear() => Cache.Clear();

    public static Hooks Get(Type type)
    {
        if (!Cache.TryGetValue(type, out var hooks))
        {
            hooks = Detect(type);
            Cache[type] = hooks;
        }
        return hooks;
    }

    private static Hooks Detect(Type type)
    {
        var hooks = Hooks.None;
        if (Overrides(type, nameof(Component.FixedUpdate)))
            hooks |= Hooks.FixedUpdate;
        if (Overrides(type, nameof(Component.Update)))
            hooks |= Hooks.Update;
        if (Overrides(type, nameof(Component.LateUpdate)))
            hooks |= Hooks.LateUpdate;
        return hooks;
    }

    private static bool Overrides(Type type, string methodName)
    {
        try
        {
            var method = type.GetMethod(methodName,
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic,
                binder: null, types: [typeof(float)], modifiers: null);
            return method is not null && method.DeclaringType != typeof(Component);
        }
        catch (AmbiguousMatchException)
        {
            return true; // необычный случай (метод скрыт через new) — лучше вызывать
        }
    }
}
