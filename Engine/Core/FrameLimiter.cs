using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Engine;

/// <summary>
/// Ограничение FPS: после кадра ждёт, пока не наступит время следующего.
/// Сначала спит (не грузит процессор), последние ~2 мс докручивает точным ожиданием.
/// </summary>
internal sealed class FrameLimiter : IDisposable
{
    private readonly bool _timerResolutionRaised;
    private long _lastFrame;

    public FrameLimiter()
    {
        // По умолчанию Windows будит потоки с шагом ~15,6 мс — слишком грубо для 100 FPS.
        // Просим точность 1 мс на время работы игры.
        if (OperatingSystem.IsWindows())
            _timerResolutionRaised = TimeBeginPeriod(1) == 0;
    }

    /// <summary>Подождать до начала следующего кадра. maxFps &lt;= 0 — без ограничения.</summary>
    public void Wait(int maxFps)
    {
        long now = Stopwatch.GetTimestamp();
        if (maxFps <= 0 || _lastFrame == 0)
        {
            _lastFrame = now;
            return;
        }

        long frameTicks = Stopwatch.Frequency / maxFps;
        long target = _lastFrame + frameTicks;
        long sleepThreshold = Stopwatch.Frequency / 500; // 2 мс

        while (true)
        {
            long remaining = target - Stopwatch.GetTimestamp();
            if (remaining <= 0)
                break;
            if (remaining > sleepThreshold)
                Thread.Sleep(1);
            else
                Thread.SpinWait(32);
        }

        // Ровный шаг без накопления ошибки. Если сильно отстали (тяжёлый кадр) — начинаем отсчёт заново.
        long after = Stopwatch.GetTimestamp();
        _lastFrame = after - target > frameTicks ? after : target;
    }

    public void Dispose()
    {
        if (_timerResolutionRaised)
            TimeEndPeriod(1);
    }

    [DllImport("winmm.dll", EntryPoint = "timeBeginPeriod")]
    private static extern uint TimeBeginPeriod(uint milliseconds);

    [DllImport("winmm.dll", EntryPoint = "timeEndPeriod")]
    private static extern uint TimeEndPeriod(uint milliseconds);
}
