using System.Text;
using System.Text.RegularExpressions;

namespace OwlEditor;

internal enum LogLevel
{
    Info,
    Warning,
    Error,
}

/// <summary>Строка консоли. File/Line — если это ошибка компиляции с местом в файле.</summary>
internal sealed record LogEntry(DateTime Time, LogLevel Level, string Text, string? File = null, int Line = 0);

/// <summary>
/// Журнал редактора: всё, что пишется в Console (движок, скрипты игры), плюс сообщения редактора и сборки.
/// Показывается в окне «Консоль» и дублируется в файл %AppData%\OwlEngine\editor.log.
/// Потокобезопасный: сборка пишет из своих потоков.
/// </summary>
internal static partial class EditorLog
{
    private const int MaxEntries = 5000;
    private static readonly object s_lock = new();
    private static readonly List<LogEntry> s_entries = new();
    private static readonly StringBuilder s_file = new();
    private static string? s_logPath;

    /// <summary>Меняется при каждой новой записи — окно консоли по нему понимает, что пора прокрутить вниз.</summary>
    public static int Version { get; private set; }

    public static int ErrorCount { get; private set; }

    public static int WarningCount { get; private set; }

    public static void Install()
    {
        try
        {
            string folder = EditorSettings.Folder;
            Directory.CreateDirectory(folder);
            s_logPath = Path.Combine(folder, "editor.log");
            File.WriteAllText(s_logPath, $"Polar Owl Engine — журнал от {DateTime.Now:dd.MM.yyyy HH:mm:ss}{Environment.NewLine}");
        }
        catch (Exception)
        {
            s_logPath = null;
        }
        Console.SetOut(new LogWriter(LogLevel.Info));
        Console.SetError(new LogWriter(LogLevel.Error));
    }

    public static void Info(string text) => Add(LogLevel.Info, text);

    public static void Warning(string text) => Add(LogLevel.Warning, text);

    public static void Error(string text) => Add(LogLevel.Error, text);

    public static void Add(LogLevel level, string text, string? file = null, int line = 0)
    {
        lock (s_lock)
        {
            s_entries.Add(new LogEntry(DateTime.Now, level, text, file, line));
            if (s_entries.Count > MaxEntries)
                s_entries.RemoveRange(0, s_entries.Count - MaxEntries);
            if (level == LogLevel.Error)
                ErrorCount++;
            else if (level == LogLevel.Warning)
                WarningCount++;
            Version++;
            s_file.Append(DateTime.Now.ToString("HH:mm:ss")).Append(level switch
            {
                LogLevel.Error => " [ошибка] ",
                LogLevel.Warning => " [внимание] ",
                _ => " ",
            }).AppendLine(text);
            if (s_file.Length > 4096)
                FlushToDiskLocked();
        }
    }

    /// <summary>Копия записей для отрисовки.</summary>
    public static void CopyTo(List<LogEntry> into)
    {
        lock (s_lock)
        {
            into.Clear();
            into.AddRange(s_entries);
        }
    }

    public static void Clear()
    {
        lock (s_lock)
        {
            s_entries.Clear();
            ErrorCount = 0;
            WarningCount = 0;
            Version++;
        }
    }

    public static void FlushToDisk()
    {
        lock (s_lock)
            FlushToDiskLocked();
    }

    private static void FlushToDiskLocked()
    {
        if (s_logPath is null || s_file.Length == 0)
            return;
        try
        {
            File.AppendAllText(s_logPath, s_file.ToString());
        }
        catch (Exception)
        {
            // журнал на диске — не главное
        }
        s_file.Clear();
    }

    /// <summary>Строка из вывода сборки (dotnet build) — ошибки и предупреждения с местом в файле.</summary>
    public static void AddBuildLine(string line)
    {
        line = line.TrimEnd();
        if (line.Length == 0)
            return;
        var match = BuildMessage().Match(line);
        if (!match.Success)
        {
            Add(line.Contains(": error ", StringComparison.Ordinal) ? LogLevel.Error
                : line.Contains(": warning ", StringComparison.Ordinal) ? LogLevel.Warning : LogLevel.Info, line);
            return;
        }
        string file = match.Groups["file"].Value.Trim();
        int lineNumber = int.Parse(match.Groups["line"].Value);
        var level = match.Groups["kind"].Value == "error" ? LogLevel.Error : LogLevel.Warning;
        string text = $"{Path.GetFileName(file)}({lineNumber}): {match.Groups["code"].Value} {match.Groups["message"].Value.Trim()}";
        Add(level, text, file, lineNumber);
    }

    // C:\Games\X\Scripts\Player.cs(12,5): error CS0103: Имя "foo" не существует [C:\Games\X\X.csproj]
    [GeneratedRegex(@"^\s*(?<file>.+?)\((?<line>\d+),\d+\)\s*:\s*(?<kind>error|warning)\s+(?<code>[A-Z]+\d+)\s*:\s*(?<message>.*?)(\s+\[[^\]]+\])?$")]
    private static partial Regex BuildMessage();

    /// <summary>Перехват Console: копит символы до конца строки и отдаёт строку в журнал.</summary>
    private sealed class LogWriter : TextWriter
    {
        private readonly LogLevel _level;
        private readonly StringBuilder _line = new();

        public LogWriter(LogLevel level) => _level = level;

        public override Encoding Encoding => Encoding.UTF8;

        public override void Write(char value)
        {
            lock (_line)
            {
                if (value == '\n')
                {
                    string text = _line.ToString().TrimEnd('\r');
                    _line.Clear();
                    Add(Classify(text), text);
                }
                else
                {
                    _line.Append(value);
                }
            }
        }

        public override void Write(string? value)
        {
            if (value is null)
                return;
            foreach (char c in value)
                Write(c);
        }

        public override void WriteLine(string? value)
        {
            Write(value);
            Write('\n');
        }

        private LogLevel Classify(string text)
        {
            if (_level == LogLevel.Error)
                return LogLevel.Error;
            if (text.StartsWith("[Warning]", StringComparison.Ordinal)) // Debug.LogWarning из скриптов Unity
                return LogLevel.Warning;
            if (text.Contains("Exception", StringComparison.Ordinal) || text.StartsWith("Ошибка", StringComparison.OrdinalIgnoreCase))
                return LogLevel.Error;
            if (text.Contains("не найден", StringComparison.OrdinalIgnoreCase) || text.Contains("Не удалось", StringComparison.Ordinal))
                return LogLevel.Warning;
            return LogLevel.Info;
        }
    }
}
