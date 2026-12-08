using Engine.Graphics;
using Engine.Input;

namespace Engine;

/// <summary>
/// Базовый класс игры. Наследуйся от него и переопредели нужные методы.
/// Порядок кадра: события ввода → FixedUpdate (0..N раз) → Update → Draw.
/// </summary>
public abstract class Game
{
    protected Game(GameConfig config)
    {
        Config = config;
        Time.FixedDeltaTime = (float)config.FixedStep;
    }

    public GameConfig Config { get; }

    public GameTime Time { get; } = new();

    public Keyboard Keyboard { get; } = new();

    /// <summary>Рендер спрайтов. Доступен начиная с Load().</summary>
    public SpriteBatch Sprites { get; internal set; } = null!;

    /// <summary>Цвет фона, которым очищается экран каждый кадр.</summary>
    public Color ClearColor { get; set; } = new(0.08f, 0.08f, 0.1f);

    public int ScreenWidth => Config.Width;

    public int ScreenHeight => Config.Height;

    internal bool QuitRequested { get; private set; }

    /// <summary>Создаёт окно и запускает игровой цикл. Возвращается, когда игра закрыта.</summary>
    public void Run() => GameHost.Run(this);

    /// <summary>Закрыть игру после текущего кадра.</summary>
    public void Quit() => QuitRequested = true;

    /// <summary>Загрузка ресурсов. Здесь уже есть окно и графика.</summary>
    protected internal virtual void Load() { }

    /// <summary>
    /// Логика с фиксированным шагом (движение, физика). Вызывается 0..N раз за кадр.
    /// Проверять «нажато в этом кадре» (WasPressed) лучше в Update.
    /// </summary>
    protected internal virtual void FixedUpdate(float dt) { }

    /// <summary>Логика раз в кадр (ввод, камера, интерфейс).</summary>
    protected internal virtual void Update(float dt) { }

    /// <summary>Отрисовка. Используй Sprites.Begin(...) / Sprites.End().</summary>
    protected internal virtual void Draw() { }

    /// <summary>Освобождение ресурсов перед закрытием.</summary>
    protected internal virtual void Unload() { }
}
