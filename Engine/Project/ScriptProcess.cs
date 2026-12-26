using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using Engine.Input;
using Engine.Scenes;

namespace Engine.Project;

// Один долгоживущий процесс на экземпляр компонента. Пока ответ не готов,
// новые кадры накапливают dt, но не блокируют отрисовку и не заполняют канал.
public abstract class ScriptProcess : Component
{
    private readonly string _extension;
    private Process? _process;
    private Task<string?>? _response;
    private long _sent;
    private float _elapsed;
    private Vector3 _sentPosition;
    private float _sentAngle;
    private volatile string? _lastError;

    protected ScriptProcess(string extension) => _extension = extension;

    public float Speed { get; set; } = 90f;

    protected internal override void Start()
    {
        if (Scene.EditMode) return;
        try
        {
            string root = Game.Config.IsEditorPlay
                ? Path.GetFullPath(Path.Combine(Content.AssetsDirectory, "..", "bin", "Debug", "net10.0"))
                : AppContext.BaseDirectory;
            string folder = Path.Combine(root, "OwlScripts", GetType().Name);
            var info = CreateStartInfo(folder, GetType().Name, _extension);
            _process = new Process { StartInfo = info };
            _process.ErrorDataReceived += (_, e) =>
            {
                if (e.Data is not null) _lastError = e.Data;
            };
            _process.Start();
            _process.BeginErrorReadLine();
            _process.StandardInput.AutoFlush = true;
        }
        catch (Exception e) { Fail(e.Message); }
    }

    internal static ProcessStartInfo CreateStartInfo(string folder, string name, string extension)
    {
        string file = Path.Combine(folder, name + extension);
        string tool = extension switch
        {
            ".py" => "python",
            ".lua" => "lua",
            ".js" or ".ts" => "node",
            ".java" => "java",
            ".go" or ".rs" or ".cpp" or ".c" => "",
            _ => throw new InvalidOperationException("Неизвестный тип скрипта " + extension)
        };
        var info = new ProcessStartInfo
        {
            FileName = tool == "" ? Path.Combine(folder, name + ".exe") : ScriptTools.Resolve(tool),
            WorkingDirectory = folder,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            UseShellExecute = false
        };
        if (extension == ".java")
        {
            info.ArgumentList.Add("-cp");
            info.ArgumentList.Add(folder);
            info.ArgumentList.Add(name);
        }
        else if (tool != "")
        {
            if (extension == ".py") info.ArgumentList.Add("-u");
            if (extension == ".ts") info.ArgumentList.Add("--experimental-strip-types");
            info.ArgumentList.Add(file);
        }
        return info;
    }

    protected internal override void Update(float dt)
    {
        if (_process == null) return;
        try
        {
            _elapsed = Math.Min(.25f, _elapsed + dt);
            if (_response is { IsCompleted: false })
            {
                if (Stopwatch.GetElapsedTime(_sent).TotalSeconds > 5)
                    Fail("Скрипт не ответил за 5 секунд.");
                return;
            }
            var model = GetComponent<Model3D>();
            if (_response != null)
            {
                string? result = _response.GetAwaiter().GetResult();
                if (result == null) throw new IOException(_lastError ?? "Процесс скрипта завершился.");
                Apply(result, model);
            }
            _sentPosition = model?.Position ?? new Vector3(Transform.Position, 0);
            _sentAngle = model?.Rotation.Y ?? Transform.Rotation * (180f / MathF.PI);
            float horizontal = Keyboard.Axis(Key.A, Key.D);
            float vertical = Keyboard.Axis(Key.S, Key.W);
            var p = _sentPosition;
            string frame = string.Create(CultureInfo.InvariantCulture, $"{_elapsed:R} {Speed:R} {p.X:R} {p.Y:R} {p.Z:R} {_sentAngle:R} {horizontal} {vertical}");
            _elapsed = 0;
            _sent = Stopwatch.GetTimestamp();
            _response = ExchangeAsync(_process.StandardInput, _process.StandardOutput, frame);
        }
        catch (Exception e) { Fail(e.Message); }
    }

    private static async Task<string?> ExchangeAsync(StreamWriter input, StreamReader output, string frame)
    {
        await input.WriteLineAsync(frame).ConfigureAwait(false);
        return await output.ReadLineAsync().ConfigureAwait(false);
    }

    private void Apply(string response, Model3D? model)
    {
        ReadOnlySpan<char> line = response;
        Span<Range> fields = stackalloc Range[5];
        int count = line.Split(fields, ' ', StringSplitOptions.RemoveEmptyEntries);
        Span<float> values = stackalloc float[4];
        if (count != values.Length) throw new FormatException("Ожидаются x y z angle.");
        for (int i = 0; i < count; i++)
            if (!float.TryParse(line[fields[i]], NumberStyles.Float, CultureInfo.InvariantCulture, out values[i])
                || !float.IsFinite(values[i])) throw new FormatException("Недопустимая координата скрипта.");

        // Сохраняем изменения физики и других компонентов между отправкой и ответом.
        var delta = new Vector3(values[0], values[1], values[2]) - _sentPosition;
        float turn = values[3] - _sentAngle;
        if (model != null)
        {
            model.Position += delta;
            model.Rotation += Vector3.UnitY * turn;
        }
        else
        {
            Transform.Position += new Vector2(delta.X, delta.Y);
            Transform.Rotation += turn * (MathF.PI / 180f);
        }
    }

    private void Fail(string error)
    {
        Console.Error.WriteLine($"[Polar Owl] {GetType().Name}{_extension}: {error}");
        StopProcess();
    }

    protected internal override void OnDestroy() => StopProcess();

    private void StopProcess()
    {
        var process = _process;
        _process = null;
        _response = null;
        if (process == null) return;
        try
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
        }
        catch (InvalidOperationException) { }
        catch (System.ComponentModel.Win32Exception e) { Console.Error.WriteLine(e.Message); }
        finally { process.Dispose(); }
    }
}

internal static class ScriptTools
{
    // Пользовательские инструменты лежат вне проекта. Не ищем интерпретатор в папке игры.
    internal static string Resolve(string name)
    {
        string custom = Environment.GetEnvironmentVariable("POLAROWL_" + name.ToUpperInvariant()) ?? "";
        if (File.Exists(custom)) return Path.GetFullPath(custom);
        foreach (string settings in new[]
        {
            Path.Combine(AppContext.BaseDirectory, "script-tools.json"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Polar Owl Engine", "script-tools.json")
        })
        {
            if (!File.Exists(settings)) continue;
            var paths = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(settings));
            if (paths != null && paths.TryGetValue(name, out string? value) && Path.IsPathFullyQualified(value) && File.Exists(value))
                return value;
        }
        string exe = name + (OperatingSystem.IsWindows() ? ".exe" : "");
        foreach (string entry in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator))
        {
            string dir = entry.Trim('"');
            if (!Path.IsPathFullyQualified(dir)) continue;
            if (name == "python" && dir.EndsWith("WindowsApps", StringComparison.OrdinalIgnoreCase)) continue;
            string path = Path.Combine(dir, exe);
            if (File.Exists(path)) return path;
        }
        if (name is "java" or "javac")
        {
            string jdk = Environment.GetEnvironmentVariable("JAVA_HOME") ?? "";
            if (Path.IsPathFullyQualified(jdk) && File.Exists(Path.Combine(jdk, "bin", exe)))
                return Path.Combine(jdk, "bin", exe);
            string android = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Android", "openjdk");
            if (Directory.Exists(android))
                foreach (string dir in Directory.EnumerateDirectories(android, "jdk-*").OrderDescending())
                    if (File.Exists(Path.Combine(dir, "bin", exe))) return Path.Combine(dir, "bin", exe);
        }
        throw new FileNotFoundException($"Не найден {exe}. Установите инструмент и добавьте его в PATH или задайте POLAROWL_{name.ToUpperInvariant()}.");
    }
}
