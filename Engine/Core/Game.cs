using Engine.Audio;
using Engine.Graphics;
using Engine.Input;
using Engine.Scenes;
using Engine.UI;

namespace Engine;

/// <summary>
/// Базовый класс игры. Наследуйся от него и переопредели нужные методы.
/// Порядок кадра: события ввода → смена сцены (если запрошена) → FixedUpdate игры и сцены (0..N раз)
/// → Update игры и сцены → отрисовка сцены → Draw игры (поверх всего).
/// </summary>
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

    /// <summary>Ограничение FPS прямо во время игры (например, из меню настроек). 0 — без ограничения.</summary>
    public int MaxFps { get; set; }

    public GameConfig Config { get; }

    public GameTime Time { get; } = new();

    public Keyboard Keyboard { get; } = new();

    public Mouse Mouse { get; } = new();

    /// <summary>Ресурсы: текстуры, шрифты, атласы. Загружать можно начиная с Load().</summary>
    public ContentManager Content { get; } = new();

    /// <summary>Звук: короткие звуки, музыка, громкости. Работает начиная с Load().</summary>
    public AudioSystem Audio { get; } = new();

    /// <summary>Сохранения: свои классы в JSON-файлы (%AppData%\ИмяИгры).</summary>
    public SaveSystem Saves { get; }

    /// <summary>Настройки игрока «ключ → значение»: записываются при выходе.</summary>
    public Preferences Prefs { get; }

    /// <summary>Окно: заголовок, полноэкранный режим. Доступно начиная с Load().</summary>
    public GameWindow Window { get; internal set; } = null!;

    /// <summary>Как игра вписана в окно (масштаб, полосы). Доступно начиная с Load().</summary>
    public ScreenScaler Screen { get; internal set; } = null!;

    /// <summary>Рендер спрайтов. Доступен начиная с Load().</summary>
    public SpriteBatch Sprites { get; internal set; } = null!;

    /// <summary>Цвет фона игры, которым очищается экран каждый кадр.</summary>
    public Color ClearColor { get; set; } = new(0.08f, 0.08f, 0.1f);

    /// <summary>Цвет полос по краям, когда пропорции окна не совпадают с игрой.</summary>
    public Color LetterboxColor { get; set; } = Color.Black;

    /// <summary>Ширина игры в виртуальных пикселях (не зависит от размера окна).</summary>
    public int ScreenWidth => Config.Width;

    /// <summary>Высота игры в виртуальных пикселях.</summary>
    public int ScreenHeight => Config.Height;

    /// <summary>Текущая сцена или null.</summary>
    public Scene? Scene { get; private set; }

    /// <summary>
    /// Интерфейс поверх всех сцен (меню паузы, настройки). Не пропадает при смене сцены
    /// и получает мышь и клавиатуру раньше интерфейса сцены.
    /// </summary>
    public UICanvas UI => _overlay ??= new UICanvas(this);

    /// <summary>Пауза: сцена не обновляется (но рисуется). Игра и её интерфейс продолжают работать.</summary>
    public bool Paused { get; set; }

    private UICanvas? _overlay;

    /// <summary>Какой курсор просит интерфейс в этом кадре (верхний слой решает первым).</summary>
    internal CursorShape? UICursorRequest { get; set; }

    internal bool QuitRequested { get; private set; }

    /// <summary>Создаёт окно и запускает игровой цикл. Возвращается, когда игра закрыта.</summary>
    public void Run() => GameHost.Run(this);

    /// <summary>Закрыть игру после текущего кадра.</summary>
    public void Quit() => QuitRequested = true;

    /// <summary>
    /// Переключиться на сцену. Смена происходит в начале следующего кадра:
    /// старая сцена выгружается (её объекты удаляются), у новой вызывается OnLoad.
    /// </summary>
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

    /// <summary>Сцена загружена (после её OnLoad). Нужно слою совместимости с Unity.</summary>
    internal event Action<Scene>? SceneLoaded;

    /// <summary>Игра закрывается (до выгрузки сцены). Нужно слою совместимости с Unity.</summary>
    internal event Action? Quitting;

    internal event Action? RuntimeUnloading;

    /// <summary>Сообщить о выходе из игры: хост — после цикла, редактор — по «Стоп».</summary>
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

    /// <summary>Редактор сцен (F1), если включён GameConfig.EnableEditor, иначе null.</summary>
    public Editor.SceneEditor? Editor { get; internal set; }

    /// <summary>Сцена стоит: пауза игры (Paused) или открытый редактор без «Играть».</summary>
    internal bool SceneFrozen => Paused || (Editor?.PausesScene ?? false);

    /// <summary>Перед первой сценой показать заставки (она загрузится после них).</summary>
    internal void StartSplash() => _pendingScene = new Boot.SplashScene(_pendingScene);

    internal void UpdateOverlayUI(float dt)
    {
        if (_overlay is null) return;
        using var profile = CpuProfiler.Scope("UI.Overlay.Update");
        _overlay.Update(dt);
    }

    /// <summary>Общая симуляция кадра для standalone и режима Play редактора. UI и рендеринг остаются у хостов.</summary>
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

    /// <summary>Освободить ресурсы до разрушения контекстов. Ошибка одного этапа не отменяет остальные.</summary>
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

    /// <summary>Загрузка ресурсов. Здесь уже есть окно и графика.</summary>
    protected internal virtual void Load() { }

    /// <summary>
    /// Логика с фиксированным шагом (движение, физика). Вызывается 0..N раз за кадр.
    /// Проверять «нажато в этом кадре» (WasPressed) лучше в Update.
    /// </summary>
    protected internal virtual void FixedUpdate(float dt) { }

    /// <summary>Логика раз в кадр (ввод, камера, интерфейс).</summary>
    protected internal virtual void Update(float dt) { }

    /// <summary>
    /// Отрисовка поверх сцены (отладка, общий интерфейс). Сцена рисуется сама.
    /// Используй Sprites.Begin(...) / Sprites.End().
    /// </summary>
    protected internal virtual void Draw() { }

    /// <summary>Освобождение ресурсов перед закрытием.</summary>
    protected internal virtual void Unload() { }
}
