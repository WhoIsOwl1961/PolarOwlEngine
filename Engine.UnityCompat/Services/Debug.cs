using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace UnityEngine;

/// <summary>Тип сообщения журнала.</summary>
public enum LogType
{
    Error = 0,
    Assert = 1,
    Warning = 2,
    Log = 3,
    Exception = 4,
}

/// <summary>
/// Журнал как в Unity. Сообщения идут в консоль (в редакторе — окно «Консоль» OwlEditor,
/// предупреждения и ошибки подсвечиваются) и в файл player.log в Application.persistentDataPath.
/// </summary>
public static class Debug
{
    private static readonly object s_lock = new();
    private static StreamWriter s_file;
    private static string s_filePath;

    public static bool isDebugBuild =>
#if DEBUG
        true;
#else
        false;
#endif

    public static bool developerConsoleVisible { get; set; }

    public static void Log(object message) => Write(LogType.Log, ToText(message), null);

    public static void Log(object message, Object context) => Log(message);

    public static void LogFormat(string format, params object[] args) => Log(string.Format(CultureInfo.InvariantCulture, format, args));

    public static void LogFormat(Object context, string format, params object[] args) => LogFormat(format, args);

    public static void LogWarning(object message) => Write(LogType.Warning, ToText(message), null);

    public static void LogWarning(object message, Object context) => LogWarning(message);

    public static void LogWarningFormat(string format, params object[] args) =>
        LogWarning(string.Format(CultureInfo.InvariantCulture, format, args));

    public static void LogWarningFormat(Object context, string format, params object[] args) => LogWarningFormat(format, args);

    public static void LogError(object message) => Write(LogType.Error, ToText(message), null);

    public static void LogError(object message, Object context) => LogError(message);

    public static void LogErrorFormat(string format, params object[] args) =>
        LogError(string.Format(CultureInfo.InvariantCulture, format, args));

    public static void LogErrorFormat(Object context, string format, params object[] args) => LogErrorFormat(format, args);

    public static void LogException(Exception exception) =>
        Write(LogType.Exception, $"{exception.GetType().Name}: {exception.Message}", exception.StackTrace);

    public static void LogException(Exception exception, Object context) => LogException(exception);

    public static void LogAssertion(object message) => Write(LogType.Assert, "Assertion failed: " + ToText(message), null);

    public static void Assert(bool condition)
    {
        if (!condition)
            LogAssertion("Assertion failed");
    }

    public static void Assert(bool condition, object message)
    {
        if (!condition)
            LogAssertion(message);
    }

    public static void Assert(bool condition, string message)
    {
        if (!condition)
            LogAssertion(message);
    }

    // Рисование линий отладки — в Unity только в окне Scene; здесь ничего не делают.

    public static void DrawLine(Vector3 start, Vector3 end)
    {
    }

    public static void DrawLine(Vector3 start, Vector3 end, Color color, float duration = 0f, bool depthTest = true)
    {
    }

    public static void DrawRay(Vector3 start, Vector3 dir)
    {
    }

    public static void DrawRay(Vector3 start, Vector3 dir, Color color, float duration = 0f, bool depthTest = true)
    {
    }

    public static void Break()
    {
    }

    public static void ClearDeveloperConsole()
    {
    }

    /// <summary>Закрыть файл журнала (новая игра — новый файл).</summary>
    internal static void CloseLogFile()
    {
        lock (s_lock)
        {
            s_file?.Dispose();
            s_file = null;
            s_filePath = null;
        }
    }

    private static string ToText(object message) => message switch
    {
        null => "Null",
        IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
        _ => message.ToString(),
    };

    private static void Write(LogType type, string text, string stackTrace)
    {
        // В консоль: предупреждения с меткой [Warning] (OwlEditor подсвечивает их жёлтым), ошибки — в поток ошибок.
        switch (type)
        {
            case LogType.Log:
                Console.WriteLine(text);
                break;
            case LogType.Warning:
                Console.WriteLine("[Warning] " + text);
                break;
            default:
                Console.Error.WriteLine(text);
                if (!string.IsNullOrEmpty(stackTrace))
                    Console.Error.WriteLine(stackTrace);
                break;
        }

        WriteToFile(type, text, stackTrace);

        try
        {
            Application.RaiseLogMessage(text, stackTrace ?? "", type);
        }
        catch (Exception)
        {
            // подписчик журнала упал — не роняем игру
        }
    }

    private static void WriteToFile(LogType type, string text, string stackTrace)
    {
        string folder = Application.persistentDataPath;
        if (string.IsNullOrEmpty(folder))
            return;
        lock (s_lock)
        {
            try
            {
                string path = Path.Combine(folder, "player.log");
                if (s_file is null || s_filePath != path)
                {
                    s_file?.Dispose();
                    Directory.CreateDirectory(folder);
                    s_file = new StreamWriter(path, append: false, new UTF8Encoding(false)) { AutoFlush = true };
                    s_filePath = path;
                    s_file.WriteLine($"NightOwl Engine (UnityCompat) — журнал от {DateTime.Now:dd.MM.yyyy HH:mm:ss}");
                }
                string label = type switch
                {
                    LogType.Warning => "[Warning] ",
                    LogType.Error => "[Error] ",
                    LogType.Assert => "[Assert] ",
                    LogType.Exception => "[Exception] ",
                    _ => "",
                };
                s_file.WriteLine($"{DateTime.Now:HH:mm:ss.fff} {label}{text}");
                if (!string.IsNullOrEmpty(stackTrace))
                    s_file.WriteLine(stackTrace);
            }
            catch (Exception)
            {
                // файл журнала занят или недоступен — консоли достаточно
                s_file = null;
                s_filePath = null;
            }
        }
    }
}
