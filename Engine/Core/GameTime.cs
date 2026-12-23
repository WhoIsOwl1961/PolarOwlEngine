namespace Engine;

/*
 * Время игры. Обновляется движком каждый кадр.
 */
public sealed class GameTime
{
    /* Сколько секунд прошло с прошлого кадра. */
    public float DeltaTime { get; internal set; }

    /* Шаг фиксированного обновления (то же значение, что приходит в FixedUpdate). */
    public float FixedDeltaTime { get; internal set; }

    /* Сколько секунд игра работает. */
    public double TotalTime { get; internal set; }

    /* Номер кадра с начала игры. */
    public long FrameCount { get; internal set; }

    /* Кадров в секунду по реальному времени кадра, включая ожидание; обновляется примерно раз в секунду. */
    public float Fps { get; internal set; }

    /*
     * Среднее время выполнения логики кадра на CPU (включая UI, FixedUpdate и Update).
     * Измеряется по часам, не включает явное ожидание VSync или ограничителя FPS.
     */
    public float UpdateMs { get; internal set; }

    /*
     * Среднее время подготовки и отправки отрисовки на CPU. Может включать ожидание драйвера.
     * Не включает SwapBuffers; это не измерение времени GPU.
     */
    public float RenderMs { get; internal set; }

    /*
     * Насколько текущий кадр находится между двумя фиксированными шагами (0..1).
     * Нужен для плавной отрисовки: Vector2.Lerp(предыдущая, текущая, Alpha).
     */
    public float Alpha { get; internal set; }

    private double _timingSeconds, _timingUpdate, _timingRender;
    private int _timingFrames;

    // Ограничиваем только шаг симуляции, никогда не время измеренного кадра.
    internal static double ClampSimulationDelta(double elapsedSeconds, double maximum) =>
        double.IsFinite(elapsedSeconds) ? Math.Clamp(elapsedSeconds, 0, maximum) : 0;

    internal void RecordFrameTiming(double wallSeconds, double updateMs, double renderMs, bool singleFrame = false)
    {
        if (!double.IsFinite(wallSeconds) || wallSeconds <= 0) return;
        if (singleFrame) ClearTimingWindow();
        _timingSeconds += wallSeconds;
        _timingUpdate += updateMs;
        _timingRender += renderMs;
        _timingFrames++;

        // Первая запись доступна сразу, затем — среднее примерно за секунду.
        // На паузе не смешиваем одиночный шаг с обычными кадрами.
        if (Fps == 0 || _timingSeconds >= 1 || singleFrame)
        {
            Fps = (float)(_timingFrames / _timingSeconds);
            UpdateMs = (float)(_timingUpdate / _timingFrames);
            RenderMs = (float)(_timingRender / _timingFrames);
        }
        if (_timingSeconds >= 1 || singleFrame) ClearTimingWindow();
    }

    internal void ResetFrameTiming()
    {
        ClearTimingWindow();
        Fps = UpdateMs = RenderMs = 0;
    }

    private void ClearTimingWindow()
    {
        _timingSeconds = _timingUpdate = _timingRender = 0;
        _timingFrames = 0;
    }
}
