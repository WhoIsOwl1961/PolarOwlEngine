using System;
using System.IO;
using System.Reflection;

namespace UnityEngine;

/* Платформа, на которой идёт игра. */
public enum RuntimePlatform
{
    WindowsPlayer = 2,
    WindowsEditor = 7,
}

/* Сведения об игре и выход, как в Unity. */
public static class Application
{
    private static string s_fallbackDataPath;

    /* Игра закрывается (окно закрыто, Application.Quit или «Стоп» в редакторе). */
    public static event Action quitting;

    /* Каждое сообщение Debug.Log/LogWarning/LogError: (текст, стек, тип). */
    public static event LogCallback logMessageReceived;

    public delegate void LogCallback(string condition, string stackTrace, LogType type);

    /*
     * Папка для сохранений и настроек: %AppData%\(папка сохранений игры).
     * Совпадает с Game.Saves.FolderPath движка.
     */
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

    /* Папка ресурсов игры (Assets). */
    public static string dataPath => UnityRuntime.ContentRoot;

    /* Папка Assets/StreamingAssets. */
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

    /* Игра идёт (в редакторе — после «Играть»). */
    public static bool isPlaying => UnityRuntime.Game is not null;

    /* Игра запущена из редактора OwlEditor. */
    public static bool isEditor => UnityRuntime.Game?.Config.IsEditorPlay
        ?? string.Equals(Assembly.GetEntryAssembly()?.GetName().Name, "OwlEditor", StringComparison.Ordinal);

    public static bool isMobilePlatform => false;

    public static bool isFocused => UnityRuntime.Game?.Window?.IsFocused ?? true;

    public static RuntimePlatform platform => isEditor ? RuntimePlatform.WindowsEditor : RuntimePlatform.WindowsPlayer;

    public static bool runInBackground { get; set; } = true;

    /* Ограничение FPS: -1 или 0 — без ограничения. */
    public static int targetFrameRate
    {
        get => UnityRuntime.Game is { } game && game.MaxFps > 0 ? game.MaxFps : -1;
        set
        {
            if (UnityRuntime.Game is { } game)
                game.MaxFps = value > 0 ? value : 0;
        }
    }

    /* Выйти из игры (в редакторе — остановить её). */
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

    /* Игра закончилась: подписки скриптов больше не нужны (в редакторе следующий запуск — с чистого листа). */
    internal static void ClearSubscribers()
    {
        quitting = null;
        logMessageReceived = null;
    }
}

/* Размер экрана игры (виртуальные пиксели) и полноэкранный режим. */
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
