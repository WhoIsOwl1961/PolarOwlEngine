using System;
using System.IO;
using System.Reflection;

namespace UnityEngine;

/// <summary>Платформа, на которой идёт игра.</summary>
public enum RuntimePlatform
{
    WindowsPlayer = 2,
    WindowsEditor = 7,
}

/// <summary>Сведения об игре и выход, как в Unity.</summary>
public static class Application
{
    private static string s_fallbackDataPath;

    /// <summary>Игра закрывается (окно закрыто, Application.Quit или «Стоп» в редакторе).</summary>
    public static event Action quitting;

    /// <summary>Каждое сообщение Debug.Log/LogWarning/LogError: (текст, стек, тип).</summary>
    public static event LogCallback logMessageReceived;

    public delegate void LogCallback(string condition, string stackTrace, LogType type);

    /// <summary>
    /// Папка для сохранений и настроек: %AppData%\(папка сохранений игры).
    /// Совпадает с Game.Saves.FolderPath движка.
    /// </summary>
    public static string persistentDataPath
    {
        get
        {
            var game = UnityRuntime.Game;
            if (game is not null)
                return game.Saves.FolderPath;
            return s_fallbackDataPath ??= Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), productName);
        }
    }

    /// <summary>Папка ресурсов игры (Assets).</summary>
    public static string dataPath => UnityRuntime.ContentRoot;

    /// <summary>Папка Assets/StreamingAssets.</summary>
    public static string streamingAssetsPath => Path.Combine(UnityRuntime.ContentRoot, "StreamingAssets");

    public static string temporaryCachePath => Path.Combine(Path.GetTempPath(), productName);

    public static string productName =>
        UnityRuntime.Game?.Config.Title
        ?? Assembly.GetEntryAssembly()?.GetCustomAttribute<AssemblyProductAttribute>()?.Product
        ?? "Game";

    public static string companyName =>
        Assembly.GetEntryAssembly()?.GetCustomAttribute<AssemblyCompanyAttribute>()?.Company ?? "";

    public static string version =>
        Assembly.GetEntryAssembly()?.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion?.Split('+')[0]
        ?? Assembly.GetEntryAssembly()?.GetName().Version?.ToString()
        ?? "1.0";

    public static string unityVersion => "NightOwl UnityCompat";

    public static string identifier => companyName + "." + productName;

    /// <summary>Игра идёт (в редакторе — после «Играть»).</summary>
    public static bool isPlaying => UnityRuntime.Game is not null;

    /// <summary>Игра запущена из редактора OwlEditor.</summary>
    public static bool isEditor => UnityRuntime.Game?.Config.IsEditorPlay
        ?? string.Equals(Assembly.GetEntryAssembly()?.GetName().Name, "OwlEditor", StringComparison.Ordinal);

    public static bool isMobilePlatform => false;

    public static bool isFocused => UnityRuntime.Game?.Window?.IsFocused ?? true;

    public static RuntimePlatform platform => isEditor ? RuntimePlatform.WindowsEditor : RuntimePlatform.WindowsPlayer;

    public static bool runInBackground { get; set; } = true;

    /// <summary>Ограничение FPS: -1 или 0 — без ограничения.</summary>
    public static int targetFrameRate
    {
        get => UnityRuntime.Game is { } game && game.MaxFps > 0 ? game.MaxFps : -1;
        set
        {
            if (UnityRuntime.Game is { } game)
                game.MaxFps = value > 0 ? value : 0;
        }
    }

    /// <summary>Выйти из игры (в редакторе — остановить её).</summary>
    public static void Quit() => UnityRuntime.Game?.Quit();

    public static void Quit(int exitCode) => Quit();

    public static void OpenURL(string url)
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception exception)
        {
            Debug.LogWarning("Application.OpenURL: " + exception.Message);
        }
    }

    internal static void RaiseQuitting() => quitting?.Invoke();

    internal static void RaiseLogMessage(string text, string stackTrace, LogType type) =>
        logMessageReceived?.Invoke(text, stackTrace, type);

    /// <summary>Игра закончилась: подписки скриптов больше не нужны (в редакторе следующий запуск — с чистого листа).</summary>
    internal static void ClearSubscribers()
    {
        quitting = null;
        logMessageReceived = null;
    }
}

/// <summary>Размер экрана игры (виртуальные пиксели) и полноэкранный режим.</summary>
public static class Screen
{
    public static int width => UnityRuntime.Game?.ScreenWidth ?? 1280;

    public static int height => UnityRuntime.Game?.ScreenHeight ?? 720;

    public static float dpi => 96f;

    public static bool fullScreen
    {
        get => UnityRuntime.Game?.Window?.IsFullscreen ?? false;
        set => UnityRuntime.Game?.Window?.SetFullscreen(value);
    }

    public static void SetResolution(int width, int height, bool fullscreen) => fullScreen = fullscreen;
}
