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
    public double FixedStep { get; init; } = 1.0 / 60.0;

    /// <summary>
    /// Папка сохранений и настроек внутри %AppData% (по умолчанию — Title).
    /// Например, "OneOwlStep/MyGame" — папка студии с папкой игры внутри.
    /// </summary>
    public string? SaveFolder { get; init; }

    /// <summary>Максимальная длительность кадра, которую учитывает цикл (защита от «спирали смерти» после лагов).</summary>
    public double MaxFrameTime { get; init; } = 0.25;
}
