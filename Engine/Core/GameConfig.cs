namespace Engine;

/*
 * Настройки запуска игры.
 */
public sealed class GameConfig
{
    /* Заголовок окна. Лучше латиницей: так он точно отобразится корректно. */
    public string Title { get; init; } = "Game";

    /*
     * Ширина игры в «виртуальных» пикселях. Игра всегда рисуется в этом разрешении
     * и масштабируется под любое окно. Это же стартовая ширина окна.
     */
    public int Width { get; init; } = 1280;

    /* Высота игры в «виртуальных» пикселях (и стартовая высота окна). */
    public int Height { get; init; } = 720;

    /* Можно ли менять размер окна мышью. */
    public bool Resizable { get; init; } = true;

    /* Запускаться сразу во весь экран. */
    public bool Fullscreen { get; init; }

    /*
     * Масштабировать только в целое число раз (×1, ×2, ×3...). Для пиксель-арта:
     * пиксели остаются ровными, но полосы по краям могут быть шире.
     */
    public bool IntegerScaling { get; init; }

    /* Вертикальная синхронизация (ограничивает FPS частотой монитора). */
    public bool VSync { get; init; } = true;

    /*
     * Ограничение FPS: 0 — без ограничения. Работает вместе с VSync:
     * итоговый FPS — меньшее из MaxFps и частоты монитора.
     */
    public int MaxFps { get; init; }

    /* Шаг фиксированного обновления в секундах (физика, логика). По умолчанию 60 раз в секунду. */
    private double _fixedStep = 1.0 / 60.0;
    public double FixedStep
    {
        get => _fixedStep;
        init => _fixedStep = double.IsFinite(value) && value > 0 && value <= float.MaxValue && (float)value > 0
            ? value
            : throw new ArgumentOutOfRangeException(nameof(FixedStep), "FixedStep must be finite and positive.");
    }

    /* Максимум шагов симуляции за один кадр. Лишнее накопленное время отбрасывается. */
    private int _maxFixedStepsPerFrame = 16;
    public int MaxFixedStepsPerFrame
    {
        get => _maxFixedStepsPerFrame;
        init => _maxFixedStepsPerFrame = value > 0
            ? value : throw new ArgumentOutOfRangeException(nameof(MaxFixedStepsPerFrame));
    }

    /* Запуск в редакторе: сохранения изолированы от обычной игры. */
    public bool IsEditorPlay { get; internal init; }

    /* Значок окна: PNG в папке Assets (например, "icon.png"). Значок .exe задаётся в .csproj (ApplicationIcon). */
    public string? Icon { get; init; }

    /*
     * Заставки перед первой сценой: логотип BRUTAL (обязателен по лицензии BRUTAL для выпущенной игры)
     * и заставка студии. Пропускаются клавишей или кликом через секунду.
     */
    public bool ShowSplash { get; init; } = true; // логотип BRUTAL показывается в любом случае

    /* Название студии для заставки (например, "One Owl Step"). null — без заставки студии. */
    public string? StudioName { get; init; }

    /* Показать отдельную фирменную заставку Polar Owl Engine после BRUTAL. По умолчанию включено. */
    public bool ShowPolarOwlSplash { get; init; } = true;

    /* Картинка студии для заставки (путь в Assets). null — нарисуется сова и название. */
    public string? StudioLogo { get; init; }

    /*
     * Редактор сцен по F1 (Dear ImGui). Включай для разработки, в выпущенной игре — выключи:
     * EnableEditor = true только в Debug, например через #if DEBUG.
     */
    public bool EnableEditor { get; init; }

    /*
     * Папка сохранений и настроек внутри %AppData% (по умолчанию — Title).
     * Например, "OneOwlStep/MyGame" — папка студии с папкой игры внутри.
     */
    public string? SaveFolder { get; init; }

    /* Максимальная длительность кадра, которую учитывает цикл (защита от «спирали смерти» после лагов). */
    private double _maxFrameTime = 0.25;
    public double MaxFrameTime
    {
        get => _maxFrameTime;
        init => _maxFrameTime = double.IsFinite(value) && value > 0 && value <= float.MaxValue
            ? value : throw new ArgumentOutOfRangeException(nameof(MaxFrameTime));
    }
}
