namespace Engine;

/// <summary>
/// Настройки запуска игры.
/// </summary>
public sealed class GameConfig
{
    /// <summary>Заголовок окна. Лучше латиницей: так он точно отобразится корректно.</summary>
    public string Title { get; init; } = "Game";

    /// <summary>Ширина окна в пикселях.</summary>
    public int Width { get; init; } = 1280;

    /// <summary>Высота окна в пикселях.</summary>
    public int Height { get; init; } = 720;

    /// <summary>Вертикальная синхронизация (ограничивает FPS частотой монитора).</summary>
    public bool VSync { get; init; } = true;

    /// <summary>Шаг фиксированного обновления в секундах (физика, логика). По умолчанию 60 раз в секунду.</summary>
    public double FixedStep { get; init; } = 1.0 / 60.0;

    /// <summary>Максимальная длительность кадра, которую учитывает цикл (защита от «спирали смерти» после лагов).</summary>
    public double MaxFrameTime { get; init; } = 0.25;
}
