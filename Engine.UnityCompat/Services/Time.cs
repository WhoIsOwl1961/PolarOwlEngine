using System.Diagnostics;

namespace UnityEngine;

/// <summary>
/// Время как в Unity: Time.deltaTime, Time.time, Time.timeScale...
/// timeScale замедляет/ускоряет время скриптов Unity и их корутин (WaitForSeconds); 0 — пауза
/// (FixedUpdate не вызывается). Движок и его компоненты живут по своему времени.
/// </summary>
public sealed class Time
{
    private static readonly Stopwatch s_realtime = Stopwatch.StartNew();
    private static double s_lastEngineTime = double.NaN;
    private static double s_time;
    private static double s_unscaledTime;
    private static double s_levelStart;
    private static float s_timeScale = 1f;
    private static float s_maximumDeltaTime = 0.3333333f;

    private Time()
    {
    }

    /// <summary>Идёт FixedUpdate скрипта: deltaTime = fixedDeltaTime.</summary>
    internal static bool InFixedStep { get; set; }

    /// <summary>Секунд с прошлого кадра (с учётом timeScale). Внутри FixedUpdate — fixedDeltaTime.</summary>
    public static float deltaTime
    {
        get
        {
            if (InFixedStep)
                return fixedDeltaTime;
            return unscaledDeltaTime * s_timeScale;
        }
    }

    /// <summary>Секунд с прошлого кадра без учёта timeScale.</summary>
    public static float unscaledDeltaTime
    {
        get
        {
            Sync();
            var game = UnityRuntime.Game;
            return game is null ? 0f : System.MathF.Min(game.Time.DeltaTime, s_maximumDeltaTime);
        }
    }

    public static float smoothDeltaTime => deltaTime;

    /// <summary>Игровое время с начала (с учётом timeScale), в секундах.</summary>
    public static float time
    {
        get
        {
            Sync();
            return (float)s_time;
        }
    }

    public static double timeAsDouble
    {
        get
        {
            Sync();
            return s_time;
        }
    }

    /// <summary>Время с начала без учёта timeScale.</summary>
    public static float unscaledTime
    {
        get
        {
            Sync();
            return (float)s_unscaledTime;
        }
    }

    public static double unscaledTimeAsDouble
    {
        get
        {
            Sync();
            return s_unscaledTime;
        }
    }

    /// <summary>Сколько игрового времени прошло с загрузки сцены.</summary>
    public static float timeSinceLevelLoad
    {
        get
        {
            Sync();
            return (float)(s_time - s_levelStart);
        }
    }

    /// <summary>Скорость времени: 1 — обычная, 0.5 — замедление, 0 — пауза.</summary>
    public static float timeScale
    {
        get => s_timeScale;
        set => s_timeScale = value < 0f ? 0f : value;
    }

    /// <summary>Шаг FixedUpdate (задаётся настройками игры, здесь только чтение).</summary>
    public static float fixedDeltaTime
    {
        get => UnityRuntime.Game?.Time.FixedDeltaTime ?? 0.02f;
        set => Debug.LogWarning("Time.fixedDeltaTime: шаг физики задаётся в GameConfig.FixedStep, изменить на лету нельзя.");
    }

    public static float fixedUnscaledDeltaTime => fixedDeltaTime;

    public static float fixedTime => time;

    public static float maximumDeltaTime
    {
        get => s_maximumDeltaTime;
        set => s_maximumDeltaTime = value;
    }

    public static int frameCount => (int)(UnityRuntime.Game?.Time.FrameCount ?? 0);

    /// <summary>Настоящих секунд с запуска игры.</summary>
    public static float realtimeSinceStartup => (float)s_realtime.Elapsed.TotalSeconds;

    public static double realtimeSinceStartupAsDouble => s_realtime.Elapsed.TotalSeconds;

    public static bool inFixedTimeStep => InFixedStep;

    /// <summary>Новая игра: время с нуля.</summary>
    internal static void Reset()
    {
        s_lastEngineTime = double.NaN;
        s_time = 0;
        s_unscaledTime = 0;
        s_levelStart = 0;
        s_timeScale = 1f;
        InFixedStep = false;
    }

    /// <summary>Сцена загружена: отсчёт timeSinceLevelLoad.</summary>
    internal static void MarkLevelLoaded()
    {
        Sync();
        s_levelStart = s_time;
    }

    /// <summary>Догнать время движка: прибавить прошедшее с прошлого раза (раз в кадр).</summary>
    internal static void Sync()
    {
        var game = UnityRuntime.Game;
        if (game is null)
            return;
        double engineTime = game.Time.TotalTime;
        if (double.IsNaN(s_lastEngineTime))
        {
            s_lastEngineTime = engineTime;
            return;
        }
        double delta = engineTime - s_lastEngineTime;
        if (delta <= 0)
            return;
        s_lastEngineTime = engineTime;
        delta = System.Math.Min(delta, s_maximumDeltaTime);
        s_unscaledTime += delta;
        s_time += delta * s_timeScale;
    }
}
