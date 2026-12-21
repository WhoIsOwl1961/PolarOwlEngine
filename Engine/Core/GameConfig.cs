namespace Engine;

/// <summary>
/// Настройки запуска игры.
/// </summary>
public sealed class GameConfig
{
    /// <summary>Заголовок окна. Лучше латиницей: так он точно отобразится корректно.</summary>
    public string Title { get; init; } = "Game";

    /// <summary>
    /// Ширина игры в «виртуальных» пикселях. Игра всегда рисуется в этом разрешении
    /// и масштабируется под любое окно. Это же стартовая ширина окна.
    /// </summary>
    public int Width { get; init; } = 1280;

    /// <summary>Высота игры в «виртуальных» пикселях (и стартовая высота окна).</summary>
    public int Height { get; init; } = 720;

    /// <summary>Можно ли менять размер окна мышью.</summary>
    public bool Resizable { get; init; } = true;

    /// <summary>Запускаться сразу во весь экран.</summary>
    public bool Fullscreen { get; init; }

    /// <summary>
    /// Масштабировать только в целое число раз (×1, ×2, ×3...). Для пиксель-арта:
    /// пиксели остаются ровными, но полосы по краям могут быть шире.
    /// </summary>
    public bool IntegerScaling { get; init; }

    /// <summary>Вертикальная синхронизация (ограничивает FPS частотой монитора).</summary>
    public bool VSync { get; init; } = true;

    /// <summary>
    /// Ограничение FPS: 0 — без ограничения. Работает вместе с VSync:
    /// итоговый FPS — меньшее из MaxFps и частоты монитора.
    /// </summary>
    public int MaxFps { get; init; }

    /// <summary>Шаг фиксированного обновления в секундах (физика, логика). По умолчанию 60 раз в секунду.</summary>
    private double _fixedStep = 1.0 / 60.0;
    public double FixedStep
    {
        get => _fixedStep;
        init => _fixedStep = double.IsFinite(value) && value > 0 && value <= float.MaxValue && (float)value > 0
            ? value
            : throw new ArgumentOutOfRangeException(nameof(FixedStep), "FixedStep must be finite and positive.");
    }

    /// <summary>Максимум шагов симуляции за один кадр. Лишнее накопленное время отбрасывается.</summary>
    private int _maxFixedStepsPerFrame = 16;
    public int MaxFixedStepsPerFrame
    {
        get => _maxFixedStepsPerFrame;
        init => _maxFixedStepsPerFrame = value > 0
            ? value : throw new ArgumentOutOfRangeException(nameof(MaxFixedStepsPerFrame));
    }

    /// <summary>Запуск в редакторе: сохранения изолированы от обычной игры.</summary>
    public bool IsEditorPlay { get; internal init; }

    /// <summary>Значок окна: PNG в папке Assets (например, "icon.png"). Значок .exe задаётся в .csproj (ApplicationIcon).</summary>
    public string? Icon { get; init; }

    /// <summary>
    /// Заставки перед первой сценой: логотип BRUTAL (обязателен по лицензии BRUTAL для выпущенной игры)
    /// и заставка студии. Пропускаются клавишей или кликом через секунду.
    /// </summary>
    public bool ShowSplash { get; init; } = true; // логотип BRUTAL показывается в любом случае

    /// <summary>Название студии для заставки (например, "One Owl Step"). null — без заставки студии.</summary>
    public string? StudioName { get; init; }

    /// <summary>Показать отдельную фирменную заставку Polar Owl Engine после BRUTAL. По умолчанию включено.</summary>
    public bool ShowPolarOwlSplash { get; init; } = true;

    /// <summary>Картинка студии для заставки (путь в Assets). null — нарисуется сова и название.</summary>
    public string? StudioLogo { get; init; }

    /// <summary>
    /// Редактор сцен по F1 (Dear ImGui). Включай для разработки, в выпущенной игре — выключи:
    /// EnableEditor = true только в Debug, например через #if DEBUG.
    /// </summary>
    public bool EnableEditor { get; init; }

    /// <summary>
    /// Папка сохранений и настроек внутри %AppData% (по умолчанию — Title).
    /// Например, "OneOwlStep/MyGame" — папка студии с папкой игры внутри.
    /// </summary>
    public string? SaveFolder { get; init; }

    /// <summary>Максимальная длительность кадра, которую учитывает цикл (защита от «спирали смерти» после лагов).</summary>
    private double _maxFrameTime = 0.25;
    public double MaxFrameTime
    {
        get => _maxFrameTime;
        init => _maxFrameTime = double.IsFinite(value) && value > 0 && value <= float.MaxValue
            ? value : throw new ArgumentOutOfRangeException(nameof(MaxFrameTime));
    }
}
