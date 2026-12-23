using Engine.Audio;
using Engine.Graphics;
using Engine.Input;
using Engine.Scenes;
using Engine.UI;

namespace Engine;

/*
 * Базовый класс игры. Наследуйся от него и переопредели нужные методы.
 * Порядок кадра: события ввода → смена сцены (если запрошена) → FixedUpdate игры и сцены (0..N раз)
 * → Update игры и сцены → отрисовка сцены → Draw игры (поверх всего).
 */
public abstract class Game
{
    private Scene? _pendingScene;
    private bool _runtimeClosed;

    protected Game(GameConfig config)
    {
        Config = config;
        Time.FixedDeltaTime = (float)config.FixedStep;
        MaxFps = config.MaxFps;
        Saves = new SaveSystem(config.SaveFolder ?? config.Title,
            config.IsEditorPlay ? Path.Combine(Path.GetTempPath(), "NightOwlEngine", "EditorPlay") : null);
        Prefs = new Preferences(Saves.FolderPath);
        Content.Audio = Audio;
    }

    /* Ограничение FPS прямо во время игры (например, из меню настроек). 0 — без ограничения. */
    public int MaxFps { get; set; }

    public GameConfig Config { get; }

    public GameTime Time { get; } = new();

    public Keyboard Keyboard { get; } = new();

    public Mouse Mouse { get; } = new();

    /* Ресурсы: текстуры, шрифты, атласы. Загружать можно начиная с Load(). */
    public ContentManager Content { get; } = new();

    /* Звук: короткие звуки, музыка, громкости. Работает начиная с Load(). */
    public AudioSystem Audio { get; } = new();

    /* Сохранения: свои классы в JSON-файлы (%AppData%\ИмяИгры). */
    public SaveSystem Saves { get; }

    /* Настройки игрока «ключ → значение»: записываются при выходе. */
    public Preferences Prefs { get; }

    /* Окно: заголовок, полноэкранный режим. Доступно начиная с Load(). */
    public GameWindow Window { get; internal set; } = null!;

    /* Как игра вписана в окно (масштаб, полосы). Доступно начиная с Load(). */
    public ScreenScaler Screen { get; internal set; } = null!;

    /* Рендер спрайтов. Доступен начиная с Load(). */
    public SpriteBatch Sprites { get; internal set; } = null!;

    /* Цвет фона игры, которым очищается экран каждый кадр. */
    public Color ClearColor { get; set; } = new(0.08f, 0.08f, 0.1f);

    /* Цвет полос по краям, когда пропорции окна не совпадают с игрой. */
    public Color LetterboxColor { get; set; } = Color.Black;

    /* Ширина игры в виртуальных пикселях (не зависит от размера окна). */
    public int ScreenWidth => Config.Width;

    /* Высота игры в виртуальных пикселях. */
    public int ScreenHeight => Config.Height;

    /* Текущая сцена или null. */
    public Scene? Scene { get; private set; }

    /*
     * Интерфейс поверх всех сцен (меню паузы, настройки). Не пропадает при смене сцены
     * и получает мышь и клавиатуру раньше интерфейса сцены.
     */
    public UICanvas UI => _overlay ??= new UICanvas(this);

    /* Пауза: сцена не обновляется (но рисуется). Игра и её интерфейс продолжают работать. */
    public bool Paused { get; set; }

    private UICanvas? _overlay;

    /* Какой курсор просит интерфейс в этом кадре (верхний слой решает первым). */
    internal CursorShape? UICursorRequest { get; set; }

    internal bool QuitRequested { get; private set; }

    /* Создаёт окно и запускает игровой цикл. Возвращается, когда игра закрыта. */
    public void Run() => GameHost.Run(this);

    /* Закрыть игру после текущего кадра. */
    public void Quit() => QuitRequested = true;

    /*
     * Переключиться на сцену. Смена происходит в начале следующего кадра:
     * старая сцена выгружается (её объекты удаляются), у новой вызывается OnLoad.
     */
    public void LoadScene(Scene scene)
    {
        ArgumentNullException.ThrowIfNull(scene);
        _pendingScene = scene;
    }

    internal Scene? PendingScene => _pendingScene;

    internal void ApplyPendingScene()
    {
        if (_pendingScene is null)
            return;
        using var profile = CpuProfiler.Scope("Scene.Transition");
        var next = _pendingScene;
        _pendingScene = null;
        Scene?.UnloadInternal();
        using var activation = CpuProfiler.Scope("Scene.Activate");
        Scene = next;
        next.LoadInternal(this);
        using var notification = CpuProfiler.Scope("Scene.NotifyLoaded");
        SceneLoaded?.Invoke(next);
    }

    /* Сцена загружена (после её OnLoad). Нужно слою совместимости с Unity. */
    internal event Action<Scene>? SceneLoaded;

    /* Игра закрывается (до выгрузки сцены). Нужно слою совместимости с Unity. */
    internal event Action? Quitting;

    internal event Action? RuntimeUnloading;

    /* Сообщить о выходе из игры: хост — после цикла, редактор — по «Стоп». */
    internal void RaiseQuitting()
    {
        try
        {
            Quitting?.Invoke();
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine($"Ошибка при выходе из игры: {exception}");
        }
    }

    internal void UnloadScene()
    {
        try { Scene?.UnloadInternal(); }
        finally
        {
            Scene = null;
            _pendingScene = null;
        }
    }

    /* Редактор сцен (F1), если включён GameConfig.EnableEditor, иначе null. */
    public Editor.SceneEditor? Editor { get; internal set; }

    /* Сцена стоит: пауза игры (Paused) или открытый редактор без «Играть». */
    internal bool SceneFrozen => Paused || (Editor?.PausesScene ?? false);

    /* Перед первой сценой показать заставки (она загрузится после них). */
    internal void StartSplash() => _pendingScene = new Boot.SplashScene(_pendingScene);

    internal void UpdateOverlayUI(float dt)
    {
        if (_overlay is null) return;
        using var profile = CpuProfiler.Scope("UI.Overlay.Update");
        _overlay.Update(dt);
    }

    /* Общая симуляция кадра для standalone и режима Play редактора. UI и рендеринг остаются у хостов. */
    internal void AdvanceSimulation(double frameTime, ref double accumulator)
    {
        using var profile = CpuProfiler.Scope("Game.Simulation");
        double frame = double.IsFinite(frameTime) ? Math.Clamp(frameTime, 0, Config.MaxFrameTime) : 0;
        double step = Config.FixedStep;
        accumulator += frame;
        int steps = 0;
        while (accumulator >= step && steps < Config.MaxFixedStepsPerFrame)
        {
            using (CpuProfiler.Scope(this, "FixedUpdate", "Game")) FixedUpdate((float)step);
            if (!SceneFrozen)
                Scene?.FixedUpdateInternal((float)step);
            accumulator -= step;
            steps++;
        }
        // После долгой задержки оставляем только долю шага, не бесконечный долг симуляции.
        if (accumulator >= step)
            accumulator %= step;

        Time.DeltaTime = (float)frame;
        Time.TotalTime += frame;
        Time.Alpha = (float)(accumulator / step);
        using (CpuProfiler.Scope(this, "Update", "Game")) Update(Time.DeltaTime);
        if (!SceneFrozen)
            Scene?.UpdateInternal(Time.DeltaTime);
        using (CpuProfiler.Scope("Audio.Update")) Audio.Update(Time.DeltaTime);
    }

    /* Освободить ресурсы до разрушения контекстов. Ошибка одного этапа не отменяет остальные. */
    internal void CloseRuntime(Action? afterScene = null)
    {
        if (_runtimeClosed)
            return;
        _runtimeClosed = true;
        Cleanup(RaiseQuitting);
        Cleanup(UnloadScene);
        Cleanup(Unload);
        Cleanup(() => RuntimeUnloading?.Invoke());
        RuntimeUnloading = null;
        if (afterScene is not null)
            Cleanup(afterScene);
        Cleanup(Prefs.SaveIfChanged);
        Cleanup(Audio.StopAllSounds);
        Cleanup(Content.Unload);
        Cleanup(Audio.Dispose);
        Cleanup(() => _overlay?.Shutdown());
        _overlay = null;
        Cleanup(() => Editor?.Dispose());
    }

    private static void Cleanup(Action action)
    {
        try { action(); }
        catch (Exception exception) { Console.Error.WriteLine($"[Game] Ошибка при завершении: {exception}"); }
    }

    internal void DrawOverlayUI(SpriteBatch sprites)
    {
        if (_overlay is null) return;
        using var profile = CpuProfiler.Scope("UI.Overlay.Draw");
        _overlay.Draw(sprites);
    }

    /* Загрузка ресурсов. Здесь уже есть окно и графика. */
    protected internal virtual void Load() { }

    /*
     * Логика с фиксированным шагом (движение, физика). Вызывается 0..N раз за кадр.
     * Проверять «нажато в этом кадре» (WasPressed) лучше в Update.
     */
    protected internal virtual void FixedUpdate(float dt) { }

    /* Логика раз в кадр (ввод, камера, интерфейс). */
    protected internal virtual void Update(float dt) { }

    /*
     * Отрисовка поверх сцены (отладка, общий интерфейс). Сцена рисуется сама.
     * Используй Sprites.Begin(...) / Sprites.End().
     */
    protected internal virtual void Draw() { }

    /* Освобождение ресурсов перед закрытием. */
    protected internal virtual void Unload() { }
}
