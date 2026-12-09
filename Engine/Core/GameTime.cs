namespace Engine;

/// <summary>
/// Время игры. Обновляется движком каждый кадр.
/// </summary>
public sealed class GameTime
{
    /// <summary>Сколько секунд прошло с прошлого кадра.</summary>
    public float DeltaTime { get; internal set; }

    /// <summary>Шаг фиксированного обновления (то же значение, что приходит в FixedUpdate).</summary>
    public float FixedDeltaTime { get; internal set; }

    /// <summary>Сколько секунд игра работает.</summary>
    public double TotalTime { get; internal set; }

    /// <summary>Номер кадра с начала игры.</summary>
    public long FrameCount { get; internal set; }

    /// <summary>Кадров в секунду (пересчитывается раз в секунду).</summary>
    public float Fps { get; internal set; }

    /// <summary>
    /// Сколько миллисекунд процессора в среднем уходит на логику кадра (FixedUpdate + Update игры и сцены).
    /// Пересчитывается раз в секунду. Не зависит от VSync — честная цена кадра.
    /// </summary>
    public float UpdateMs { get; internal set; }

    /// <summary>
    /// Сколько миллисекунд процессора в среднем уходит на подготовку отрисовки (сбор, сортировка, спрайты).
    /// Пересчитывается раз в секунду. Ожидание VSync и работа видеокарты сюда не входят.
    /// </summary>
    public float RenderMs { get; internal set; }

    /// <summary>
    /// Насколько текущий кадр находится между двумя фиксированными шагами (0..1).
    /// Нужен для плавной отрисовки: Vector2.Lerp(предыдущая, текущая, Alpha).
    /// </summary>
    public float Alpha { get; internal set; }
}
