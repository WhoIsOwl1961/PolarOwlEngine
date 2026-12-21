using System.Numerics;
using Engine.Graphics;
using Engine.Input;
using Engine.Physics;
using Engine.Serialization;
using Engine.UI;

namespace Engine.Scenes;

/// <summary>
/// Сцена: набор объектов, камера и логика уровня или экрана (меню, уровень, магазин).
/// Наследуйся, создавай объекты в OnLoad, переключай через Game.LoadScene(new МояСцена()).
/// Каждый кадр: Start новых компонентов → FixedUpdate → Update → OnUpdate → LateUpdate → отрисовка.
/// </summary>
public partial class Scene
{
    private readonly List<GameObject> _objects = new();
    private readonly List<Component> _pendingStart = new();
    private readonly List<GameObject> _destroyQueue = new();

    // Списки «кому что вызывать»: компонент попадает сюда при Start, только если переопределил метод.
    private readonly List<Component> _fixedUpdaters = new();
    private readonly List<Component> _updaters = new();
    private readonly List<Component> _lateUpdaters = new();
    private readonly List<Component> _renderers = new();

    private readonly List<RenderItem> _worldQueue = new();
    private readonly List<RenderItem> _screenQueue = new();
    private Game? _game;
    private bool _unloading;
    private UICanvas? _ui;
    private PhysicsWorld? _physics;

    /// <summary>Игра, в которой загружена сцена.</summary>
    public Game Game =>
        _game ?? throw new InvalidOperationException("Сцена ещё не загружена: используй Game.LoadScene(...).");

    /// <summary>Камера сцены: через неё рисуется мир.</summary>
    public Camera2D Camera { get; } = new();

    /// <summary>
    /// Интерфейс сцены: кнопки, панели, поля. Добавляй элементы через UI.Add(...).
    /// Рисуется поверх мира, получает мышь раньше компонентов сцены.
    /// </summary>
    public UICanvas UI => _ui ??= new UICanvas(Game);

    /// <summary>
    /// Физика сцены (Box2D): гравитация, лучи, поиск коллайдеров в области.
    /// Создаётся сама, когда на сцене появляется первый Rigidbody или коллайдер.
    /// </summary>
    public PhysicsWorld Physics => _physics ??= new PhysicsWorld(this);

    /// <summary>Есть ли у сцены физика (чтобы не создавать её лишний раз).</summary>
    public bool HasPhysics => _physics is not null;

    public IReadOnlyList<GameObject> Objects => _objects;

    public int ObjectCount => _objects.Count;

    public bool IsLoaded => _game is not null;

    /// <summary>
    /// Сцена открыта в редакторе для правки: это просто данные. Компоненты не просыпаются (Awake),
    /// не запускаются (Start) и не обновляются — свой код игры работает только после «Играть».
    /// Задаётся до загрузки сцены.
    /// </summary>
    internal bool EditMode { get; set; }

    public int ScreenWidth => Game.ScreenWidth;

    public int ScreenHeight => Game.ScreenHeight;

    protected Keyboard Keyboard => Game.Keyboard;

    protected Mouse Mouse => Game.Mouse;

    protected GameTime Time => Game.Time;

    protected ContentManager Content => Game.Content;

    /// <summary>Создать объект. parent — родитель (позиция объекта станет относительной).</summary>
    /// <summary>
    /// Создать объект из префаба: var box = Instantiate(Content.LoadPrefab("Prefabs/box.prefab"), позиция).
    /// </summary>
    public GameObject Instantiate(Prefab prefab, Vector2 position, GameObject? parent = null) =>
        SceneSerializer.Instantiate(this, prefab.Data, position, parent)
        ?? throw new InvalidOperationException($"Префаб «{prefab.Name}» пустой.");

    public GameObject CreateGameObject(string name = "GameObject", GameObject? parent = null)
    {
        if (_unloading)
            throw new InvalidOperationException("Нельзя добавлять объекты в выгружаемую сцену.");
        if (parent is not null && (parent.Scene != this || parent.IsDestroyed))
            throw new InvalidOperationException("Родитель должен принадлежать этой сцене и быть живым.");
        var gameObject = new GameObject(this, name);
        if (parent is not null)
            gameObject.Transform.SetParent(parent.Transform, keepWorldPosition: false);
        _objects.Add(gameObject);
        return gameObject;
    }

    /// <summary>Первый объект с таким именем или null.</summary>
    public GameObject? Find(string name)
    {
        foreach (var gameObject in _objects)
        {
            if (!gameObject.IsDestroyed && gameObject.Name == name)
                return gameObject;
        }
        return null;
    }

    /// <summary>Первый объект с таким тегом или null.</summary>
    public GameObject? FindWithTag(string tag)
    {
        foreach (var gameObject in _objects)
        {
            if (!gameObject.IsDestroyed && gameObject.Tag == tag)
                return gameObject;
        }
        return null;
    }

    /// <summary>Все объекты с таким тегом — дописываются в results.</summary>
    public void FindAllWithTag(string tag, List<GameObject> results)
    {
        foreach (var gameObject in _objects)
        {
            if (!gameObject.IsDestroyed && gameObject.Tag == tag)
                results.Add(gameObject);
        }
    }

    /// <summary>Первый компонент нужного типа во всей сцене или null.</summary>
    public T? FindComponent<T>() where T : class
    {
        foreach (var gameObject in _objects)
        {
            if (gameObject.IsDestroyed)
                continue;
            var component = gameObject.GetComponent<T>();
            if (component is not null)
                return component;
        }
        return null;
    }

    /// <summary>Все компоненты нужного типа во всей сцене — дописываются в results.</summary>
    public void FindComponents<T>(List<T> results) where T : class
    {
        foreach (var gameObject in _objects)
        {
            if (!gameObject.IsDestroyed)
                gameObject.GetComponents(results);
        }
    }

    /// <summary>Удалить объект вместе с детьми. Объект пропадёт в конце текущего шага.</summary>
    public void Destroy(GameObject gameObject)
    {
        if (gameObject.IsDestroyed || gameObject.Scene != this)
            return;
        MarkDestroyed(gameObject);
    }

    /// <summary>Создание объектов сцены. Здесь уже доступны Game, Keyboard, Mouse и т. д.</summary>
    protected virtual void OnLoad() { }

    /// <summary>Логика сцены с фиксированным шагом (после FixedUpdate компонентов).</summary>
    protected virtual void OnFixedUpdate(float dt) { }

    /// <summary>Логика сцены раз в кадр (после Update компонентов, до LateUpdate).</summary>
    protected virtual void OnUpdate(float dt) { }

    /// <summary>Вызывается перед выгрузкой сцены (до удаления объектов).</summary>
    protected virtual void OnUnload() { }

    internal void RegisterComponent(Component component)
    {
        if (component is Model3D model && (!component.Reattached || !_models.Contains(model))) _models.Add(model);
        if (component is SceneCamera3D camera && (!component.Reattached || !_cameras.Contains(camera))) _cameras.Add(camera);
        if (!EditMode)
            _pendingStart.Add(component);
    }

    internal void LoadInternal(Game game)
    {
        using var profile = CpuProfiler.Scope("Scene.Load");
        _game = game;
        using (CpuProfiler.Scope(this, "OnLoad", "Scene")) OnLoad();
        RunStarts();
    }

    internal void UnloadInternal()
    {
        if (_unloading)
            return;
        _unloading = true;
        using var profile = CpuProfiler.Scope("Scene.Unload");
        try
        {
            if (!EditMode)
                using (CpuProfiler.Scope(this, "OnUnload", "Scene")) Cleanup(OnUnload);
            var objects = _objects.ToArray();
            foreach (var gameObject in objects)
                gameObject.IsDestroyed = true;
            if (!EditMode)
                foreach (var gameObject in objects)
                    DestroyCallbacks(gameObject);
            foreach (var gameObject in objects)
                gameObject.Transform.DetachFromParent();

            Cleanup(() => _gpu3D?.Dispose());
            _gpu3D = null;
            _models.Clear();
            _cameras.Clear();
            _world3D.Objects.Clear();
            _objects.Clear();
            _pendingStart.Clear();
            _destroyQueue.Clear();
            _fixedUpdaters.Clear();
            _updaters.Clear();
            _lateUpdaters.Clear();
            _renderers.Clear();
            _worldQueue.Clear();
            _screenQueue.Clear();
            Cleanup(() => _ui?.Shutdown());
            _ui = null;
            Cleanup(() => _physics?.Dispose());
            _physics = null;
        }
        finally
        {
            _game = null;
            _unloading = false;
        }
    }

    private static void Cleanup(Action action)
    {
        try { action(); }
        catch (Exception exception) { Console.Error.WriteLine($"[Scene] Ошибка при уничтожении: {exception}"); }
    }

    private static void DestroyCallbacks(GameObject gameObject)
    {
        // OnDestroy может убрать соседний компонент или уничтожить другой объект.
        // Снимок и одноразовый NotifyDestroy позволяют обработать всех оставшихся.
        foreach (var component in gameObject.ComponentList.ToArray())
            if (ReferenceEquals(component.Owner, gameObject))
                Cleanup(component.NotifyDestroy);
    }

    internal void FixedUpdateInternal(float dt)
    {
        using var profile = CpuProfiler.Scope("Scene.FixedUpdate");
        RunStarts();
        RunPhase(_fixedUpdaters, Phase.FixedUpdate, dt);
        using (CpuProfiler.Scope(this, "OnFixedUpdate", "Scene")) OnFixedUpdate(dt);
        // Физика — после FixedUpdate: силы и скорости, заданные в нём, сработают в этом же шаге.
        _physics?.Step(dt);
        FlushDestroyed();
    }

    /// <summary>Интерфейс сцены обновляется в начале кадра, до физики и компонентов.</summary>
    internal void UpdateUI(float dt)
    {
        if (_ui is null) return;
        using var profile = CpuProfiler.Scope("UI.Scene.Update");
        _ui.Update(dt);
    }

    internal void UpdateInternal(float dt)
    {
        using var profile = CpuProfiler.Scope("Scene.Update");
        // Плавное положение физических тел между шагами — до Update, чтобы камера и код видели его.
        if (_physics is not null)
            using (CpuProfiler.Scope("Physics.Interpolate")) _physics.Interpolate(Game.Time.Alpha);
        RunStarts();
        RunPhase(_updaters, Phase.Update, dt);
        using (CpuProfiler.Scope(this, "OnUpdate", "Scene")) OnUpdate(dt);
        RunPhase(_lateUpdaters, Phase.LateUpdate, dt);

        // Объекты, созданные в этом кадре, получат Start и сразу появятся на экране.
        RunStarts();
        FlushDestroyed();
    }

    /// <summary>Вызывается перед отрисовкой сцены (слой Unity ставит камеру).</summary>
    internal Action? BeforeDraw { get; set; }

    internal void DrawInternal(SpriteBatch sprites)
    {
        using var profile = CpuProfiler.Scope("Render.Scene");
        if (BeforeDraw is not null)
            using (CpuProfiler.Scope("Render.BeforeDraw")) BeforeDraw.Invoke();
        Draw3D((float)sprites.ScreenWidth / sprites.ScreenHeight);
        using (CpuProfiler.Scope("Render.2D.BuildQueue"))
        {
            _worldQueue.Clear();
            _screenQueue.Clear();

            // Обходим только рисующие компоненты; заодно выкидываем из списка удалённые.
            int count = _renderers.Count;
            int write = 0;
            for (int read = 0; read < count; read++)
            {
                var component = _renderers[read];
                var owner = component.Owner;
                if (owner is null || owner.IsDestroyed || owner.Scene != this)
                    continue;
                _renderers[write++] = component;
                if (!component.Started || !component.Enabled || !owner.IsActiveInHierarchy)
                    continue;

                var renderable = (IRenderable)component;
                var item = new RenderItem(renderable, renderable.Layer, renderable.SortKey, read);
                if (renderable.ScreenSpace)
                    _screenQueue.Add(item);
                else
                    _worldQueue.Add(item);
            }
            _renderers.RemoveRange(write, count - write);
        }

        // Мир — через камеру сцены.
        using (CpuProfiler.Scope("Render.2D.World"))
        {
            SortIfNeeded(_worldQueue);
            sprites.Begin(Camera);
            for (int i = 0; i < _worldQueue.Count; i++)
                _worldQueue[i].Renderable.Render(sprites);
            _physics?.DrawDebug(sprites);
            sprites.End();
        }

        // Интерфейс — в экранных координатах поверх мира.
        if (_screenQueue.Count > 0)
        {
            using var screenProfile = CpuProfiler.Scope("Render.2D.Screen");
            SortIfNeeded(_screenQueue);
            sprites.Begin();
            for (int i = 0; i < _screenQueue.Count; i++)
                _screenQueue[i].Renderable.Render(sprites);
            sprites.End();
        }

        using (CpuProfiler.Scope(this, "DrawCustom", "Scene")) DrawCustom(sprites);

        // Интерфейс сцены — поверх всего.
        if (_ui is not null)
            using (CpuProfiler.Scope("UI.Scene.Draw")) _ui.Draw(sprites);
    }

    /// <summary>
    /// Редактор: нарисовать сцену через свою матрицу вида (окно «Сцена» со своей камерой).
    /// Рисуются все включённые объекты — и запущенные, и нет (в режиме правки Start не вызывается).
    /// screenView — куда рисовать экранные объекты (надписи интерфейса); null — не рисовать их.
    /// </summary>
    internal void DrawEditor(SpriteBatch sprites, Matrix3x2 worldView, Matrix3x2? screenView)
    {
        using var profile = CpuProfiler.Scope("Editor.Scene.Render2D");
        _worldQueue.Clear();
        _screenQueue.Clear();
        int order = 0;
        for (int i = 0; i < _objects.Count; i++)
        {
            var gameObject = _objects[i];
            if (gameObject.IsDestroyed || !gameObject.IsActiveInHierarchy)
                continue;
            var components = gameObject.ComponentList;
            for (int j = 0; j < components.Count; j++)
            {
                if (!components[j].Enabled || components[j] is not IRenderable renderable)
                    continue;
                var item = new RenderItem(renderable, renderable.Layer, renderable.SortKey, order++);
                if (renderable.ScreenSpace)
                    _screenQueue.Add(item);
                else
                    _worldQueue.Add(item);
            }
        }

        SortIfNeeded(_worldQueue);
        sprites.Begin(worldView);
        for (int i = 0; i < _worldQueue.Count; i++)
            _worldQueue[i].Renderable.Render(sprites);
        sprites.End();

        if (screenView is { } view && _screenQueue.Count > 0)
        {
            SortIfNeeded(_screenQueue);
            sprites.Begin(view);
            for (int i = 0; i < _screenQueue.Count; i++)
                _screenQueue[i].Renderable.Render(sprites);
            sprites.End();
        }
        _worldQueue.Clear();
        _screenQueue.Clear();
    }

    /// <summary>Редактор: убрать удалённые объекты (в режиме правки шагов игры нет, а список надо чистить).</summary>
    internal void EditorFlush() => FlushDestroyed();

    /// <summary>Своё рисование сцены движка (заставки) — после объектов, под интерфейсом.</summary>
    internal virtual void DrawCustom(SpriteBatch sprites)
    {
    }

    /// <summary>
    /// Вызывает метод нужной фазы у компонентов из списка и попутно убирает из него удалённые.
    /// В списках только компоненты, которые этот метод действительно переопределили.
    /// </summary>
    private void RunPhase(List<Component> list, Phase phase, float dt)
    {
        string method = phase switch { Phase.FixedUpdate => "FixedUpdate", Phase.LateUpdate => "LateUpdate", _ => "Update" };
        using var profile = CpuProfiler.Scope(phase switch
        {
            Phase.FixedUpdate => "Scene.Components.FixedUpdate", Phase.LateUpdate => "Scene.Components.LateUpdate", _ => "Scene.Components.Update"
        });
        int count = list.Count;
        int write = 0;
        for (int read = 0; read < count; read++)
        {
            var component = list[read];
            var owner = component.Owner;
            if (owner is null || owner.IsDestroyed || owner.Scene != this)
                continue;
            list[write++] = component;
            if (!component.Started || !component.Enabled || !owner.IsActiveInHierarchy)
                continue;

            using var callback = CpuProfiler.Scope(component, method, "Component");
            switch (phase)
            {
                case Phase.FixedUpdate:
                    component.FixedUpdate(dt);
                    break;
                case Phase.Update:
                    component.Update(dt);
                    break;
                case Phase.LateUpdate:
                    component.LateUpdate(dt);
                    break;
            }
        }

        // Если во время фазы список пополнился, сдвигаем новые элементы к оставшимся.
        int appended = list.Count - count;
        for (int i = 0; i < appended; i++)
            list[write + i] = list[count + i];
        int keep = write + appended;
        list.RemoveRange(keep, list.Count - keep);
    }

    // Чаще всего объекты уже идут в нужном порядке (один слой, порядок создания) —
    // тогда сортировка не нужна: хватает одной быстрой проверки.
    private static void SortIfNeeded(List<RenderItem> queue)
    {
        using var profile = CpuProfiler.Scope("Render.2D.Sort");
        for (int i = 1; i < queue.Count; i++)
        {
            if (CompareRenderItems(queue[i - 1], queue[i]) > 0)
            {
                queue.Sort(CompareRenderItems);
                return;
            }
        }
    }

    private void MarkDestroyed(GameObject gameObject)
    {
        gameObject.IsDestroyed = true;
        _destroyQueue.Add(gameObject);
        var children = gameObject.Transform.Children;
        for (int i = 0; i < children.Count; i++)
        {
            if (!children[i].GameObject.IsDestroyed)
                MarkDestroyed(children[i].GameObject);
        }
    }

    private void RunStarts()
    {
        int count = _pendingStart.Count;
        if (count == 0)
            return;
        using var profile = CpuProfiler.Scope("Scene.StartComponents");

        int write = 0;
        for (int i = 0; i < count; i++)
        {
            var component = _pendingStart[i];
            var owner = component.Owner;
            if (owner is null || owner.IsDestroyed || owner.Scene != this || component.Started)
                continue; // объект удалён, перенесён или уже запущен

            if (component.Enabled && owner.IsActiveInHierarchy)
            {
                component.Started = true;
                RegisterStarted(component);
                using (CpuProfiler.Scope(component, "Start", "Component")) component.Start();
            }
            else
            {
                _pendingStart[write++] = component; // подождёт, пока объект включат
            }
        }

        // Компоненты, добавленные прямо во время Start, сдвигаем к остальным ожидающим.
        int appended = _pendingStart.Count - count;
        for (int i = 0; i < appended; i++)
            _pendingStart[write + i] = _pendingStart[count + i];
        int keep = write + appended;
        _pendingStart.RemoveRange(keep, _pendingStart.Count - keep);
    }

    // Запускаем компонент в работу: заносим в списки только тех фаз, которые он переопределил.
    private void RegisterStarted(Component component)
    {
        var hooks = ComponentHooks.Get(component.GetType());
        if ((hooks & ComponentHooks.Hooks.FixedUpdate) != 0 && (!component.Reattached || !_fixedUpdaters.Contains(component)))
            _fixedUpdaters.Add(component);
        if ((hooks & ComponentHooks.Hooks.Update) != 0 && (!component.Reattached || !_updaters.Contains(component)))
            _updaters.Add(component);
        if ((hooks & ComponentHooks.Hooks.LateUpdate) != 0 && (!component.Reattached || !_lateUpdaters.Contains(component)))
            _lateUpdaters.Add(component);
        if (component is IRenderable && (!component.Reattached || !_renderers.Contains(component)))
            _renderers.Add(component);
    }

    private void FlushDestroyed()
    {
        if (_destroyQueue.Count == 0)
            return;
        using var profile = CpuProfiler.Scope("Scene.DestroyComponents");

        // OnDestroy может удалить ещё объекты — они попадут в конец очереди и тоже обработаются.
        for (int i = 0; i < _destroyQueue.Count && !EditMode; i++)
        {
            DestroyCallbacks(_destroyQueue[i]);
        }
        for (int i = 0; i < _destroyQueue.Count; i++)
            _destroyQueue[i].Transform.DetachFromParent();

        // Из списков фаз и отрисовки удалённые компоненты уберутся сами при следующем проходе.
        _objects.RemoveAll(static gameObject => gameObject.IsDestroyed);
        _destroyQueue.Clear();
    }

    private static int CompareRenderItems(RenderItem a, RenderItem b)
    {
        int result = a.Layer.CompareTo(b.Layer);
        if (result != 0)
            return result;
        result = a.SortKey.CompareTo(b.SortKey);
        return result != 0 ? result : a.Order.CompareTo(b.Order);
    }

    private enum Phase
    {
        FixedUpdate,
        Update,
        LateUpdate,
    }

    private readonly record struct RenderItem(IRenderable Renderable, int Layer, float SortKey, int Order);
}
