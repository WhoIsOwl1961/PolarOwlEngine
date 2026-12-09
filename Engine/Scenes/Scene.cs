using Engine.Graphics;
using Engine.Input;
using Engine.Physics;
using Engine.UI;

namespace Engine.Scenes;

/// <summary>
/// Сцена: набор объектов, камера и логика уровня или экрана (меню, уровень, магазин).
/// Наследуйся, создавай объекты в OnLoad, переключай через Game.LoadScene(new МояСцена()).
/// Каждый кадр: Start новых компонентов → FixedUpdate → Update → OnUpdate → LateUpdate → отрисовка.
/// </summary>
public class Scene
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

    public int ScreenWidth => Game.ScreenWidth;

    public int ScreenHeight => Game.ScreenHeight;

    protected Keyboard Keyboard => Game.Keyboard;

    protected Mouse Mouse => Game.Mouse;

    protected GameTime Time => Game.Time;

    protected ContentManager Content => Game.Content;

    /// <summary>Создать объект. parent — родитель (позиция объекта станет относительной).</summary>
    public GameObject CreateGameObject(string name = "GameObject", GameObject? parent = null)
    {
        var gameObject = new GameObject(this, name);
        _objects.Add(gameObject);
        if (parent is not null)
            gameObject.Transform.SetParent(parent.Transform, keepWorldPosition: false);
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

    internal void RegisterComponent(Component component) => _pendingStart.Add(component);

    internal void LoadInternal(Game game)
    {
        _game = game;
        OnLoad();
        RunStarts();
    }

    internal void UnloadInternal()
    {
        OnUnload();
        // Индексы, а не foreach: OnDestroy может создавать или удалять объекты.
        for (int i = 0; i < _objects.Count; i++)
        {
            var gameObject = _objects[i];
            if (gameObject.IsDestroyed)
                continue;
            gameObject.IsDestroyed = true;
            var components = gameObject.ComponentList;
            for (int j = 0; j < components.Count; j++)
                components[j].OnDestroy();
        }
        _objects.Clear();
        _pendingStart.Clear();
        _destroyQueue.Clear();
        _fixedUpdaters.Clear();
        _updaters.Clear();
        _lateUpdaters.Clear();
        _renderers.Clear();
        _worldQueue.Clear();
        _screenQueue.Clear();
        _ui?.Shutdown();
        _ui = null;
        _physics?.Dispose();
        _physics = null;
        _game = null;
    }

    internal void FixedUpdateInternal(float dt)
    {
        RunStarts();
        RunPhase(_fixedUpdaters, Phase.FixedUpdate, dt);
        OnFixedUpdate(dt);
        // Физика — после FixedUpdate: силы и скорости, заданные в нём, сработают в этом же шаге.
        _physics?.Step(dt);
        FlushDestroyed();
    }

    /// <summary>Интерфейс сцены обновляется в начале кадра, до физики и компонентов.</summary>
    internal void UpdateUI(float dt) => _ui?.Update(dt);

    internal void UpdateInternal(float dt)
    {
        // Плавное положение физических тел между шагами — до Update, чтобы камера и код видели его.
        _physics?.Interpolate(Game.Time.Alpha);
        RunStarts();
        RunPhase(_updaters, Phase.Update, dt);
        OnUpdate(dt);
        RunPhase(_lateUpdaters, Phase.LateUpdate, dt);

        // Объекты, созданные в этом кадре, получат Start и сразу появятся на экране.
        RunStarts();
        FlushDestroyed();
    }

    internal void DrawInternal(SpriteBatch sprites)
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
            if (owner is null || owner.IsDestroyed)
                continue;
            _renderers[write++] = component;
            if (!component.Enabled || !owner.IsActiveInHierarchy)
                continue;

            var renderable = (IRenderable)component;
            var item = new RenderItem(renderable, renderable.Layer, renderable.SortKey, read);
            if (renderable.ScreenSpace)
                _screenQueue.Add(item);
            else
                _worldQueue.Add(item);
        }
        _renderers.RemoveRange(write, count - write);

        // Мир — через камеру сцены.
        SortIfNeeded(_worldQueue);
        sprites.Begin(Camera);
        for (int i = 0; i < _worldQueue.Count; i++)
            _worldQueue[i].Renderable.Render(sprites);
        _physics?.DrawDebug(sprites);
        sprites.End();

        // Интерфейс — в экранных координатах поверх мира.
        if (_screenQueue.Count > 0)
        {
            SortIfNeeded(_screenQueue);
            sprites.Begin();
            for (int i = 0; i < _screenQueue.Count; i++)
                _screenQueue[i].Renderable.Render(sprites);
            sprites.End();
        }

        // Интерфейс сцены — поверх всего.
        _ui?.Draw(sprites);
    }

    /// <summary>
    /// Вызывает метод нужной фазы у компонентов из списка и попутно убирает из него удалённые.
    /// В списках только компоненты, которые этот метод действительно переопределили.
    /// </summary>
    private static void RunPhase(List<Component> list, Phase phase, float dt)
    {
        int count = list.Count;
        int write = 0;
        for (int read = 0; read < count; read++)
        {
            var component = list[read];
            var owner = component.Owner;
            if (owner is null || owner.IsDestroyed)
                continue;
            list[write++] = component;
            if (!component.Enabled || !owner.IsActiveInHierarchy)
                continue;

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

        int write = 0;
        for (int i = 0; i < count; i++)
        {
            var component = _pendingStart[i];
            var owner = component.Owner;
            if (owner is null || owner.IsDestroyed)
                continue; // объект удалён — Start уже не нужен

            if (component.Enabled && owner.IsActiveInHierarchy)
            {
                component.Started = true;
                RegisterStarted(component);
                component.Start();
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
        if ((hooks & ComponentHooks.Hooks.FixedUpdate) != 0)
            _fixedUpdaters.Add(component);
        if ((hooks & ComponentHooks.Hooks.Update) != 0)
            _updaters.Add(component);
        if ((hooks & ComponentHooks.Hooks.LateUpdate) != 0)
            _lateUpdaters.Add(component);
        if (component is IRenderable)
            _renderers.Add(component);
    }

    private void FlushDestroyed()
    {
        if (_destroyQueue.Count == 0)
            return;

        // OnDestroy может удалить ещё объекты — они попадут в конец очереди и тоже обработаются.
        for (int i = 0; i < _destroyQueue.Count; i++)
        {
            var components = _destroyQueue[i].ComponentList;
            for (int j = 0; j < components.Count; j++)
                components[j].OnDestroy();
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
