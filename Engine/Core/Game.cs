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

    protected Game(GameConfig config)
    {
        Config = config;
        Time.FixedDeltaTime = (float)config.FixedStep;
        MaxFps = config.MaxFps;
        Saves = new SaveSystem(config.SaveFolder ?? config.Title);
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

    internal void ApplyPendingScene()
    {
        if (_pendingScene is null)
            return;
        var next = _pendingScene;
        _pendingScene = null;
        Scene?.UnloadInternal();
        Scene = next;
        next.LoadInternal(this);
    }

    internal void UnloadScene()
    {
        Scene?.UnloadInternal();
        Scene = null;
        _pendingScene = null;
    }

    internal void UpdateOverlayUI(float dt) => _overlay?.Update(dt);

    internal void DrawOverlayUI(SpriteBatch sprites) => _overlay?.Draw(sprites);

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
