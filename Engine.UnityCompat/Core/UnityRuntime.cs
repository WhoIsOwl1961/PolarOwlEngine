using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;
using Engine.Input;
using Engine.Serialization;
using EngineComponent = Engine.Scenes.Component;
using EngineGameObject = Engine.Scenes.GameObject;
using EngineScene = Engine.Scenes.Scene;
using NVector2 = System.Numerics.Vector2;

namespace UnityEngine;

/// <summary>
/// Связь слоя Unity с движком: какая игра идёт, время, [RuntimeInitializeOnLoadMethod], Application.quitting,
/// события мыши (OnMouseDown...), отложенный Destroy, Instantiate.
/// Подключается сам: в собранной игре — из ProjectGame, в редакторе — по «Играть»,
/// в остальных случаях — при первом Awake скрипта. Свою игру на Game движка можно подключить вручную:
/// UnityRuntime.Attach(game).
/// </summary>
public static class UnityRuntime
{
    /// <summary>Пикселей виртуального экрана в одной единице мира Unity (при Camera.orthographicSize по умолчанию).</summary>
    public const float PixelsPerUnit = 100f;

    private static readonly List<MethodInfo> s_afterSceneLoad = new();
    private static readonly List<DelayedDestroy> s_delayedDestroy = new();
    private static readonly List<MonoBehaviour> s_deferredAwakes = new();
    private static EngineScene s_driverScene;
    private static UnityDriver s_driver;
    private static GameObject s_hover;
    private static GameObject s_pressed;
    private static long s_lastTickFrame = -1;
    private static int s_deferDepth;
    private static bool s_warnedDontDestroy;

    /// <summary>Игра, к которой подключён слой (или null).</summary>
    public static Engine.Game Game { get; private set; }

    /// <summary>Текущая сцена игры (не сцена в режиме правки редактора).</summary>
    public static EngineScene CurrentScene => Game?.Scene is { EditMode: false } scene ? scene : null;

    /// <summary>Номер кадра движка (корутины шагают не чаще раза в кадр).</summary>
    internal static long FrameId => Game?.Time.FrameCount ?? 0;

    /// <summary>Полный путь к папке ресурсов игры (Assets).</summary>
    internal static string ContentRoot =>
        Game is { } game
            ? Path.GetFullPath(game.Content.GetPath(""))
            : Path.Combine(AppContext.BaseDirectory, "Assets");

    // ---------- Подключение ----------

    /// <summary>
    /// Подключить слой к игре. assemblies — сборки со скриптами (в них ищутся [RuntimeInitializeOnLoadMethod]);
    /// без них берутся все загруженные сборки, которые ссылаются на Engine.UnityCompat.
    /// Можно вызывать повторно — второй раз для той же игры ничего не делает.
    /// </summary>
    public static void Attach(Engine.Game game, params Assembly[] assemblies)
    {
        ArgumentNullException.ThrowIfNull(game);
        if (ReferenceEquals(Game, game))
            return;
        if (Game is not null)
            Detach(Game);

        Game = game;
        Time.Reset();
        s_lastTickFrame = -1;
        game.SceneLoaded += OnSceneLoaded;
        game.Quitting += OnQuitting;
        game.RuntimeUnloading += OnRuntimeUnloading;

        RunInitializers(assemblies);

        // Подключили посреди сцены (из её OnLoad или из Awake скрипта) — мышь и камера нужны уже в ней.
        if (CurrentScene is { } scene)
            EnsureDriver(scene);
    }

    /// <summary>Отключить слой от игры (редактор — по «Стоп»). Сбрасывает всё, что держат статические поля.</summary>
    public static void Detach(Engine.Game game)
    {
        if (game is null || !ReferenceEquals(Game, game))
            return;
        game.SceneLoaded -= OnSceneLoaded;
        game.Quitting -= OnQuitting;
        game.RuntimeUnloading -= OnRuntimeUnloading;
        Game = null;
        s_afterSceneLoad.Clear();
        s_delayedDestroy.Clear();
        s_deferredAwakes.Clear();
        s_driverScene = null;
        s_driver = null;
        s_hover = null;
        s_pressed = null;
        s_deferDepth = 0;
        s_lastTickFrame = -1;
        MonoBehaviour.Messages.Clear();
        SpriteRenderer.ClearRegistry();
        Camera.ClearRegistry();
        Canvas.ClearRegistry();
        UI.UISystem.Reset();
        EventSystems.EventSystem.ClearCurrent();
        Animator.ClearRegistry();
        Resources.ClearCache();
        Texture2D.ReleaseOwnedTextures();
        Application.ClearSubscribers();
        Debug.CloseLogFile();
        Time.Reset();
    }

    /// <summary>Скрипт проснулся в сцене: подключить слой (если ещё нет) и создать служебный объект сцены.</summary>
    internal static void EnsureAttached(EngineScene scene)
    {
        if (scene is null || scene.EditMode || !scene.IsLoaded)
            return;
        if (!ReferenceEquals(Game, scene.Game))
            Attach(scene.Game);
        EnsureDriver(scene);
    }

    /// <summary>Сцена для new GameObject(...).</summary>
    internal static EngineScene RequireScene()
    {
        var scene = CurrentScene;
        if (scene is null)
            throw new InvalidOperationException(
                "Нет запущенной сцены: new GameObject и Instantiate работают в игре (после загрузки сцены). " +
                "Если игра сделана на Game движка, вызови UnityEngine.UnityRuntime.Attach(game).");
        EnsureDriver(scene);
        return scene;
    }

    private static void EnsureDriver(EngineScene scene)
    {
        if (scene is null || scene.EditMode || !scene.IsLoaded || scene is Engine.Boot.SplashScene || !ReferenceEquals(scene.Game, Game))
            return;
        if (ReferenceEquals(s_driverScene, scene) && s_driver?.Owner is { IsDestroyed: false })
            return;

        s_driverScene = scene;
        var holder = scene.CreateGameObject("[Unity]");
        holder.SaveWithScene = false;
        s_driver = holder.AddComponent(new UnityDriver());

        // Мир Unity: Y вверх, (0,0) в центре экрана, 100 пикселей на единицу — всё в камере сцены.
        Camera.ApplyDefault(scene);
        scene.BeforeDraw = () => Camera.ApplyToScene(scene);
    }

    /// <summary>Сцена слоя Unity (у неё камера в единицах Unity).</summary>
    internal static bool IsUnityScene(EngineScene scene) => scene is not null && ReferenceEquals(scene, s_driverScene);

    private static void OnSceneLoaded(EngineScene scene)
    {
        if (scene.EditMode)
            return;
        Time.MarkLevelLoaded();
        s_hover = null;
        s_pressed = null;
        if (scene is Engine.Boot.SplashScene)
            return;
        EnsureDriver(scene);
        RunAfterSceneLoad();
    }

    private static void OnRuntimeUnloading()
    {
        if (Game is { } game)
            Detach(game);
    }

    private static void OnQuitting()
    {
        var scene = CurrentScene;
        if (scene is not null)
        {
            foreach (var gameObject in scene.Objects.ToArray())
            {
                if (gameObject.IsDestroyed)
                    continue;
                foreach (var component in gameObject.Components.ToArray())
                {
                    if (component is MonoBehaviour behaviour)
                        behaviour.SendApplicationQuit();
                }
            }
        }
        try
        {
            Application.RaiseQuitting();
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
        }
    }

    // ---------- Кадр ----------

    /// <summary>Раз в кадр: время, отложенные Destroy и инициализация после загрузки сцены.</summary>
    internal static void Tick()
    {
        if (Game is null)
            return;
        long frame = FrameId;
        if (frame == s_lastTickFrame)
            return;
        s_lastTickFrame = frame;
        Time.Sync();
        if (s_afterSceneLoad.Count > 0 && CurrentScene is { } scene && scene is not Engine.Boot.SplashScene)
            RunAfterSceneLoad();
        ProcessDelayedDestroy();
    }

    /// <summary>OnMouseEnter/Over/Exit/Down/Drag/Up/UpAsButton по спрайту под курсором.</summary>
    internal static void UpdateMouse(EngineScene scene)
    {
        var game = Game;
        if (game is null || !ReferenceEquals(scene, CurrentScene))
            return;
        var mouse = game.Mouse;

        // Сначала интерфейс Unity (Canvas): если курсор над ним, спрайты мира мышь не получают.
        UI.UISystem.ProcessPointer(scene, mouse);

        GameObject hit = null;
        if (mouse.IsInsideScreen && !mouse.IsOverUI)
            hit = SpriteRenderer.HitTest(scene, MouseWorld())?.gameObject;

        if (!ReferenceEquals(hit, s_hover))
        {
            var previous = s_hover;
            s_hover = hit;
            if (previous is not null && previous.IsAlive)
                SendMouse(previous, MonoBehaviour.Message.OnMouseExit);
            if (hit is not null)
                SendMouse(hit, MonoBehaviour.Message.OnMouseEnter);
        }
        if (s_hover is not null && s_hover.IsAlive)
            SendMouse(s_hover, MonoBehaviour.Message.OnMouseOver);

        if (mouse.WasPressed(MouseButton.Left))
        {
            if (s_hover is not null && s_hover.IsAlive)
            {
                s_pressed = s_hover;
                SendMouse(s_pressed, MonoBehaviour.Message.OnMouseDown);
            }
        }
        else if (s_pressed is not null && s_pressed.IsAlive && mouse.IsDown(MouseButton.Left))
        {
            SendMouse(s_pressed, MonoBehaviour.Message.OnMouseDrag);
        }

        if (mouse.WasReleased(MouseButton.Left) && s_pressed is not null)
        {
            var pressed = s_pressed;
            s_pressed = null;
            if (pressed.IsAlive)
            {
                SendMouse(pressed, MonoBehaviour.Message.OnMouseUp);
                if (ReferenceEquals(pressed, s_hover))
                    SendMouse(pressed, MonoBehaviour.Message.OnMouseUpAsButton);
            }
        }
    }

    /// <summary>Курсор в мире Unity (через камеру текущей сцены).</summary>
    internal static Vector2 MouseWorld()
    {
        var game = Game;
        var scene = CurrentScene;
        if (game is null || scene is null)
            return Vector2.zero;
        if (IsUnityScene(scene))
            Camera.ApplyToScene(scene);
        return scene.Camera.ScreenToWorld(game.Mouse.Position, game.ScreenWidth, game.ScreenHeight);
    }

    private static void SendMouse(GameObject target, MonoBehaviour.Message message)
    {
        foreach (var component in target.Native.Components.ToArray())
        {
            if (component is MonoBehaviour behaviour)
                behaviour.SendMouse(message);
        }
    }

    internal static void DriverDestroyed(UnityDriver driver)
    {
        if (ReferenceEquals(s_driver, driver))
        {
            s_driver = null;
            s_driverScene = null;
        }
    }

    // ---------- [RuntimeInitializeOnLoadMethod] ----------

    private static void RunInitializers(Assembly[] assemblies)
    {
        var sources = assemblies is { Length: > 0 } ? assemblies.Where(a => a is not null).Distinct() : FindScriptAssemblies();
        var methods = new List<(MethodInfo Method, RuntimeInitializeLoadType When)>();
        foreach (var assembly in sources)
        {
            Type[] types;
            try
            {
                types = assembly.GetTypes();
            }
            catch (ReflectionTypeLoadException exception)
            {
                types = exception.Types.Where(t => t is not null).ToArray();
            }
            foreach (var type in types)
            {
                foreach (var method in type.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    var attribute = method.GetCustomAttribute<RuntimeInitializeOnLoadMethodAttribute>();
                    if (attribute is null)
                        continue;
                    if (method.GetParameters().Length != 0 || method.ContainsGenericParameters)
                    {
                        Debug.LogError($"[RuntimeInitializeOnLoadMethod] {type.Name}.{method.Name}: метод должен быть статическим и без параметров.");
                        continue;
                    }
                    methods.Add((method, attribute.loadType));
                }
            }
        }

        // Порядок Unity: SubsystemRegistration → AfterAssembliesLoaded → BeforeSplashScreen → BeforeSceneLoad → AfterSceneLoad.
        static int Rank(RuntimeInitializeLoadType when) => when switch
        {
            RuntimeInitializeLoadType.SubsystemRegistration => 0,
            RuntimeInitializeLoadType.AfterAssembliesLoaded => 1,
            RuntimeInitializeLoadType.BeforeSplashScreen => 2,
            RuntimeInitializeLoadType.BeforeSceneLoad => 3,
            _ => 4,
        };

        foreach (var (method, when) in methods.OrderBy(m => Rank(m.When)))
        {
            if (when == RuntimeInitializeLoadType.AfterSceneLoad)
                s_afterSceneLoad.Add(method);
            else
                InvokeStatic(method);
        }
    }

    private static void RunAfterSceneLoad()
    {
        if (s_afterSceneLoad.Count == 0)
            return;
        var methods = s_afterSceneLoad.ToArray();
        s_afterSceneLoad.Clear();
        foreach (var method in methods)
            InvokeStatic(method);
    }

    private static void InvokeStatic(MethodInfo method)
    {
        try
        {
            method.Invoke(null, null);
        }
        catch (TargetInvocationException exception)
        {
            Debug.LogException(exception.InnerException ?? exception);
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
        }
    }

    private static IEnumerable<Assembly> FindScriptAssemblies()
    {
        string self = typeof(UnityRuntime).Assembly.GetName().Name;
        foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            if (assembly.IsDynamic || AssemblyLoadContext.GetLoadContext(assembly) is { IsCollectible: true })
                continue;
            bool references;
            try
            {
                references = assembly.GetReferencedAssemblies().Any(n => n.Name == self);
            }
            catch (Exception)
            {
                continue;
            }
            if (references)
                yield return assembly;
        }
    }

    // ---------- Сравнение с null ----------

    internal static bool SameObject(Object x, Object y)
    {
        bool xNull = x is null || !x.IsAlive;
        bool yNull = y is null || !y.IsAlive;
        if (xNull || yNull)
            return xNull && yNull;
        return ReferenceEquals(x, y);
    }

    internal static bool SameComponent(Component x, Component y)
    {
        bool xNull = x is null || !x.IsAlive;
        bool yNull = y is null || !y.IsAlive;
        if (xNull || yNull)
            return xNull && yNull;
        return ReferenceEquals(x, y);
    }

    // ---------- Destroy ----------

    internal static void Destroy(object target, float delay)
    {
        if (target is null)
            return;
        if (delay > 0f)
        {
            s_delayedDestroy.Add(new DelayedDestroy(target, Time.time + delay));
            return;
        }
        switch (target)
        {
            case GameObject gameObject:
                if (gameObject.IsAlive)
                    gameObject.Native.Destroy();
                break;
            case Transform:
                Debug.LogError("Can't destroy Transform component. Destroy the GameObject instead.");
                break;
            case EngineComponent component:
                component.Owner?.RemoveComponent(component);
                break;
            case Object asset:
                asset.DestroyAsset();
                break;
        }
    }

    private static void ProcessDelayedDestroy()
    {
        if (s_delayedDestroy.Count == 0)
            return;
        float now = Time.time;
        var due = s_delayedDestroy.Where(d => now >= d.At).ToArray();
        s_delayedDestroy.RemoveAll(d => now >= d.At);
        foreach (var item in due)
            Destroy(item.Target, 0f);
    }

    internal static void WarnDontDestroyOnLoad()
    {
        if (s_warnedDontDestroy)
            return;
        s_warnedDontDestroy = true;
        Debug.LogWarning("DontDestroyOnLoad: объекты не переносятся между сценами движка. Храни общие данные в статических полях или в Game.");
    }

    // ---------- Instantiate ----------

    internal static bool TryDeferAwake(MonoBehaviour behaviour)
    {
        if (s_deferDepth == 0)
            return false;
        s_deferredAwakes.Add(behaviour);
        return true;
    }

    internal static T Instantiate<T>(T original, Transform parent, bool worldPositionStays, Vector3? position, Quaternion? rotation)
        where T : class
    {
        if (original is null)
            throw new ArgumentException("The Object you want to instantiate is null.");

        GameObject source;
        switch ((object)original)
        {
            case GameObject gameObject:
                source = gameObject;
                break;
            case Transform transform:
                source = transform.gameObject;
                break;
            case EngineComponent component:
                source = GameObject.Wrap(component.Owner);
                break;
            case Object asset:
                return (T)(object)asset.CloneAsset();
            default:
                throw new NotSupportedException($"Instantiate: тип {original.GetType().Name} нельзя скопировать.");
        }
        if (source is null || !source.IsAlive)
            throw new ArgumentException("The Object you want to instantiate is null or destroyed.");

        var scene = RequireScene();
        var map = new Dictionary<object, object>(ReferenceEqualityComparer.Instance);
        var pending = new List<(EngineComponent Source, EngineComponent Copy, EngineGameObject Owner)>();
        List<EngineGameObject> created = new();
        GameObject clone;

        s_deferDepth++;
        try
        {
            var root = CloneHierarchy(scene, source.Native, null, map, pending, created);
            clone = GameObject.Wrap(root);
            var from = source.transform;
            var to = clone.transform;
            if (to is RectTransform)
            {
                // Интерфейс: якоря уже скопированы; родитель — как просили.
                if (parent is not null)
                    to.SetParent(parent, worldPositionStays);
            }
            else if (parent is not null && !worldPositionStays)
            {
                to.SetParent(parent, false);
                to.localPosition = from.localPosition;
                to.localRotation = from.localRotation;
                to.localScale = from.localScale;
            }
            else
            {
                to.position = from.position;
                to.rotation = from.rotation;
                var lossy = from.lossyScale;
                to.localScale = lossy;
                if (parent is not null)
                    to.SetParent(parent, true);
            }
            if (position.HasValue)
                to.position = position.Value;
            if (rotation.HasValue)
                to.rotation = rotation.Value;

            foreach (var (src, copy, _) in pending)
                CopyState(src, copy, map);
            foreach (var (_, copy, owner) in pending)
                owner.AddComponent(copy);
        }
        catch
        {
            foreach (var createdObject in created)
                scene.Destroy(createdObject);
            s_deferredAwakes.RemoveAll(behaviour => behaviour.Owner is null || behaviour.Owner.IsDestroyed);
            throw;
        }
        finally
        {
            s_deferDepth--;
        }

        if (s_deferDepth == 0 && s_deferredAwakes.Count > 0)
        {
            var awakes = s_deferredAwakes.ToArray();
            s_deferredAwakes.Clear();
            foreach (var behaviour in awakes)
                behaviour.RunDeferredAwake();
        }

        return (object)original switch
        {
            GameObject => (T)(object)clone,
            Transform => (T)(object)clone.transform,
            _ => (T)map[original],
        };
    }

    private static EngineGameObject CloneHierarchy(EngineScene scene, EngineGameObject source, EngineGameObject parent,
        Dictionary<object, object> map, List<(EngineComponent, EngineComponent, EngineGameObject)> pending,
        List<EngineGameObject> created)
    {
        var copy = scene.CreateGameObject(source.Name, parent);
        created.Add(copy);
        copy.Tag = source.Tag;
        copy.IsActive = source.IsActive;
        copy.SaveWithScene = source.SaveWithScene;

        var sourceWrapper = GameObject.Wrap(source);
        var copyWrapper = GameObject.Wrap(copy);
        copyWrapper.layer = sourceWrapper.layer;
        if (sourceWrapper.transform is RectTransform sourceRect)
        {
            // Элемент интерфейса: всё положение — в якорях.
            var copyRect = copyWrapper.EnsureRectTransform();
            copyRect.anchorMin = sourceRect.anchorMin;
            copyRect.anchorMax = sourceRect.anchorMax;
            copyRect.pivot = sourceRect.pivot;
            copyRect.anchoredPosition3D = sourceRect.anchoredPosition3D;
            copyRect.sizeDelta = sourceRect.sizeDelta;
        }
        else
        {
            copyWrapper.transform.localPosition = sourceWrapper.transform.localPosition;
        }
        copyWrapper.transform.localRotation = sourceWrapper.transform.localRotation;
        copyWrapper.transform.localScale = sourceWrapper.transform.localScale;

        map[source] = copy;
        map[source.Transform] = copy.Transform;
        map[sourceWrapper] = copyWrapper;
        map[sourceWrapper.transform] = copyWrapper.transform;

        foreach (var component in source.Components)
        {
            if (component is UnityDriver)
                continue;
            var instance = (EngineComponent)Activator.CreateInstance(component.GetType(), nonPublic: true);
            map[component] = instance;
            pending.Add((component, instance, copy));
        }

        foreach (var child in source.Transform.Children.ToArray())
        {
            if (!child.GameObject.IsDestroyed)
                CloneHierarchy(scene, child.GameObject, copy, map, pending, created);
        }
        return copy;
    }

    /// <summary>Скопировать настройки компонента: у компонентов Unity — поля, у компонентов движка — свойства.</summary>
    private static void CopyState(EngineComponent source, EngineComponent copy, Dictionary<object, object> map)
    {
        copy.Enabled = source.Enabled;
        if (source is Component)
        {
            for (var type = source.GetType(); type is not null && type != typeof(EngineComponent); type = type.BaseType)
            {
                foreach (var field in type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    // Служебные настройки встроенных компонентов остаются совместимыми; у скриптов
                    // копируются только сериализуемые поля, а не private runtime state и подписки.
                    bool builtIn = field.DeclaringType.Assembly == typeof(MonoBehaviour).Assembly;
                    if (!ShouldCopyField(field, builtIn))
                        continue;
                    field.SetValue(copy, Remap(field.GetValue(source), map));
                }
            }
            if (source is Behaviour behaviour)
                ((Behaviour)copy).enabled = behaviour.enabled;
            return;
        }

        foreach (var property in ComponentRegistry.GetProperties(source.GetType()))
        {
            try
            {
                property.SetValue(copy, Remap(property.GetValue(source), map));
            }
            catch (Exception)
            {
                // свойство не принимает значение (например, проверка в set) — оставляем по умолчанию
            }
        }
        if (source is ICustomSerialization custom && copy is ICustomSerialization target)
        {
            var data = new System.Text.Json.Nodes.JsonObject();
            custom.SaveData(data);
            target.LoadData(data);
        }
    }

    private static bool ShouldCopyField(FieldInfo field, bool builtIn = false) =>
        !field.IsStatic && !field.IsLiteral && !field.IsInitOnly
        && !field.IsDefined(typeof(NonSerializedAttribute), false)
        && !typeof(Delegate).IsAssignableFrom(field.FieldType)
        && (builtIn || ((field.IsPublic || field.IsDefined(typeof(SerializeField), false)
            || field.IsDefined(typeof(SerializeReference), false))
            && IsSerializableFieldType(field.FieldType, field.IsDefined(typeof(SerializeReference), false))));

    private static bool IsSerializableFieldType(Type type, bool managedReference)
    {
        if (typeof(Delegate).IsAssignableFrom(type)) return false;
        if (typeof(Object).IsAssignableFrom(type) || typeof(EngineComponent).IsAssignableFrom(type)
            || type.IsPrimitive || type.IsEnum || type == typeof(string) || type.IsValueType
            || typeof(Events.UnityEventBase).IsAssignableFrom(type)) return true;
        if (type.IsArray && type.GetArrayRank() == 1)
            return IsSerializableFieldType(type.GetElementType(), managedReference);
        if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(List<>))
            return IsSerializableFieldType(type.GetGenericArguments()[0], managedReference);
        return (managedReference || type.IsDefined(typeof(SerializableAttribute), false))
            && !typeof(IDictionary).IsAssignableFrom(type);
    }

    /// <summary>Ссылки на объекты и компоненты внутри копии переводятся на их копии (как в Unity).</summary>
    private static object Remap(object value, Dictionary<object, object> map)
    {
        if (value is null)
            return null;
        if (map.TryGetValue(value, out var mapped))
            return mapped;
        // События (onClick и т. п.): у копии свои подписчики, как в Unity (подписки из кода не копируются).
        if (value is Events.UnityEventBase)
            return Activator.CreateInstance(value.GetType());
        // Отступы раскладок и т. п. — свои у копии.
        if (value is RectOffset offset)
            return new RectOffset(offset.left, offset.right, offset.top, offset.bottom);
        if (value is Object || value is EngineComponent || value is EngineGameObject
            || value is Engine.Scenes.Transform)
            return value; // внешняя ссылка или ресурс-asset, который не клонируется с GameObject
        if (value is Array array && array.Rank == 1)
        {
            var result = (Array)array.Clone();
            map[value] = result;
            for (int i = 0; i < result.Length; i++)
                result.SetValue(Remap(array.GetValue(i), map), i);
            return result;
        }
        var type = value.GetType();
        if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(List<>))
        {
            var source = (IList)value;
            var result = (IList)Activator.CreateInstance(type, source.Count);
            map[value] = result;
            foreach (var item in source)
                result.Add(Remap(item, map));
            return result;
        }
        if (value is Delegate)
            return null;
        if (type.IsPrimitive || type.IsEnum || type == typeof(string))
            return value;

        // Сериализуемый объект получает собственное состояние; map также обрабатывает циклы
        // и общие managed-ссылки внутри клона. Не запускаем конструкторы при копировании данных.
        if (type.IsDefined(typeof(SerializableAttribute), false) && !typeof(IDictionary).IsAssignableFrom(type)
            && !type.IsValueType)
        {
            var result = System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(type);
            map[value] = result;
            for (var t = type; t is not null && t != typeof(object); t = t.BaseType)
            {
                foreach (var field in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                    if (ShouldCopyField(field))
                        field.SetValue(result, Remap(field.GetValue(value), map));
            }
            return result;
        }
        return value;
    }

    // ---------- Поиск ----------

    internal static T FindObjectOfType<T>(bool includeInactive) where T : class
    {
        var scene = CurrentScene;
        if (scene is null)
            return null;
        foreach (var gameObject in scene.Objects)
        {
            if (gameObject.IsDestroyed || (!includeInactive && !gameObject.IsActiveInHierarchy))
                continue;
            if (typeof(T) == typeof(GameObject))
                return (T)(object)GameObject.Wrap(gameObject);
            foreach (var component in gameObject.Components)
            {
                if (component is T match)
                    return match;
            }
        }
        return null;
    }

    internal static List<T> FindObjectsOfType<T>(bool includeInactive) where T : class
    {
        var results = new List<T>();
        var scene = CurrentScene;
        if (scene is null)
            return results;
        foreach (var gameObject in scene.Objects)
        {
            if (gameObject.IsDestroyed || (!includeInactive && !gameObject.IsActiveInHierarchy))
                continue;
            if (typeof(T) == typeof(GameObject))
            {
                results.Add((T)(object)GameObject.Wrap(gameObject));
                continue;
            }
            foreach (var component in gameObject.Components)
            {
                if (component is T match)
                    results.Add(match);
            }
        }
        return results;
    }

    // ---------- Вызов методов по имени ----------

    /// <summary>Вызвать метод по имени (SendMessage, Invoke). Нет метода — ничего не происходит.</summary>
    internal static void InvokeMessage(object target, string methodName, object argument = null)
    {
        if (target is null || string.IsNullOrEmpty(methodName))
            return;
        MethodInfo best = null;
        for (var type = target.GetType(); type is not null && best is null; type = type.BaseType)
        {
            foreach (var method in type.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            {
                if (method.Name != methodName || method.ContainsGenericParameters)
                    continue;
                int count = method.GetParameters().Length;
                if (count == 1 && argument is not null)
                {
                    best = method;
                    break;
                }
                if (count == 0)
                    best ??= method;
            }
        }
        if (best is null)
            return;
        try
        {
            using var profile = Engine.CpuProfiler.Scope(target, methodName, "Event");
            object result = best.Invoke(target, best.GetParameters().Length == 1 ? new[] { argument } : null);
            if (result is IEnumerator routine && target is MonoBehaviour behaviour)
                behaviour.StartCoroutine(routine);
        }
        catch (TargetInvocationException exception)
        {
            Debug.LogException(exception.InnerException ?? exception);
        }
        catch (ArgumentException exception)
        {
            Debug.LogException(exception);
        }
    }

    private readonly record struct DelayedDestroy(object Target, float At);
}

/// <summary>Служебный компонент сцены слоя Unity: раз в кадр двигает время и рассылает события мыши.</summary>
internal sealed class UnityDriver : EngineComponent
{
    protected internal override void Update(float dt)
    {
        UnityRuntime.Tick();
        UnityRuntime.UpdateMouse(Owner.Scene);
    }

    protected internal override void OnDestroy() => UnityRuntime.DriverDestroyed(this);
}
