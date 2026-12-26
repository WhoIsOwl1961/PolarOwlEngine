using System.Buffers.Binary;
using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text;
using Engine.Scenes;

namespace Engine.Project;

/// <summary>Generated component for a v2 script. One worker per script type per scene.</summary>
public abstract class ExternalScript : ScriptActor
{
    internal string Extension { get; }
    internal float Elapsed, Scroll;
    internal bool Jump, MouseClick;

    protected ExternalScript(string extension) => Extension = extension;

    protected internal sealed override void Start()
    {
        base.Start();
        Elapsed = Scroll = 0;
        Jump = MouseClick = false;
        if (!Scene.EditMode) Scene.AddScript(this);
    }

    protected internal sealed override void OnDestroy() => Scene.RemoveScript(this);

    internal ProcessStartInfo CreateWorker()
    {
        string root = Game.Config.IsEditorPlay
            ? Path.GetFullPath(Path.Combine(Content.AssetsDirectory, "..", "bin", "Debug", "net10.0"))
            : AppContext.BaseDirectory;
        string name = GetType().Name;
        var info = ScriptProcess.CreateStartInfo(Path.Combine(root, "OwlScripts", name), name, Extension);
        info.StandardInputEncoding = new UTF8Encoding(false);
        info.StandardOutputEncoding = new UTF8Encoding(false);
        return info;
    }
}

internal sealed class ScriptBatch : IDisposable
{
    private readonly string _name;
    private NamedPipeServerStream? _toLua, _fromLua;
    private Task? _ready;
    private readonly List<ExternalScript> _actors = [];
    private readonly List<ExternalScript> _sent = [];
    private Process? _process;
    private Task? _pending;
    private long _started;
    private volatile string? _error;
    private byte[] _request = [], _response = [];
    private const int Stride = 128;

    internal ScriptBatch(ExternalScript actor)
    {
        _name = actor.GetType().Name + actor.Extension;
        try
        {
            if (!BitConverter.IsLittleEndian || Marshal.SizeOf<ScriptFrame>() != Stride)
                throw new PlatformNotSupportedException("Требуется формат кадра v2 little endian.");
            var info = actor.CreateWorker();
            if (actor.Extension == ".lua" && OperatingSystem.IsWindows()) OpenLuaPipes(info);
            _process = new Process { StartInfo = info };
            _process.ErrorDataReceived += (_, e) =>
            {
                if (e.Data is not { Length: > 0 } line) return;
                if (_error == null || !char.IsWhiteSpace(line[0]) && !line.StartsWith("stack traceback", StringComparison.Ordinal))
                    _error = line;
            };
            _process.Start();
            _process.BeginErrorReadLine();
        }
        catch (Exception ex) { Fail(ex); }
    }

    internal void Add(ExternalScript actor) => _actors.Add(actor);

    internal bool Remove(ExternalScript actor)
    {
        int i = _actors.IndexOf(actor);
        if (i >= 0)
        {
            _actors[i] = _actors[^1];
            _actors.RemoveAt(_actors.Count - 1);
        }
        return _actors.Count == 0;
    }

    internal void Update(ScriptFrame inputs, float dt)
    {
        if (_process == null) return;
        try
        {
            bool waiting = _pending is { IsCompleted: false };
            if (waiting && Stopwatch.GetElapsedTime(_started).TotalSeconds > .25)
            {
                if (_process.HasExited) throw new IOException("Скрипт завершился.");
                if (Stopwatch.GetElapsedTime(_started).TotalSeconds > 5)
                    throw new TimeoutException("Нет ответа в течение 5 секунд.");
            }
            if (!waiting)
            {
                if (_pending != null)
                {
                    _pending.GetAwaiter().GetResult();
                    _pending = null;
                    Receive();
                }
                int bytes = checked(4 + Stride * _actors.Count);
                if (_request.Length < bytes)
                {
                    int capacity = Math.Max(bytes, _request.Length * 2);
                    _request = new byte[capacity];
                    _response = new byte[capacity];
                }
                _sent.Clear();
            }
            var frames = MemoryMarshal.Cast<byte, ScriptFrame>(_request.AsSpan(4));
            foreach (var actor in _actors)
            {
                if (!actor.IsActiveAndEnabled || actor.GameObject.IsDestroyed) continue;
                actor.Elapsed = Math.Min(.25f, actor.Elapsed + dt);
                actor.Jump |= inputs.JumpPressed != 0;
                actor.MouseClick |= inputs.MousePressed != 0;
                actor.Scroll += inputs.Scroll;
                if (waiting) continue;
                var frame = actor.Capture(inputs, actor.Elapsed);
                frame.JumpPressed = actor.Jump ? 1 : 0;
                frame.MousePressed = actor.MouseClick ? 1 : 0;
                frame.Scroll = actor.Scroll;
                actor.Elapsed = actor.Scroll = 0;
                actor.Jump = actor.MouseClick = false;
                frames[_sent.Count] = frame;
                _sent.Add(actor);
            }
            if (waiting || _sent.Count == 0) return;
            _started = Stopwatch.GetTimestamp();
            BinaryPrimitives.WriteInt32LittleEndian(_request, _sent.Count);
            _pending = ExchangeBinary(_process, 4 + _sent.Count * Stride);
        }
        catch (Exception ex) { Fail(ex); }
    }

    private void Receive()
    {
        if (BinaryPrimitives.ReadInt32LittleEndian(_response) != _sent.Count)
            throw new InvalidDataException("Неверное число объектов. Используйте stderr для сообщений скрипта.");
        var sent = MemoryMarshal.Cast<byte, ScriptFrame>(_request.AsSpan(4));
        var received = MemoryMarshal.Cast<byte, ScriptFrame>(_response.AsSpan(4));
        for (int i = 0; i < _sent.Count; i++)
            if (sent[i].Id != received[i].Id || !received[i].ValidOutput())
                throw new InvalidDataException($"Некорректный ответ для объекта {sent[i].Id}.");
        for (int i = 0; i < _sent.Count; i++)
            _sent[i].Apply(sent[i], received[i]);
    }

    // On Windows Lua's stdin is text-only. Private binary pipes prevent CR/LF and Ctrl-Z conversion.
    private void OpenLuaPipes(ProcessStartInfo info)
    {
        string prefix = "PolarOwl-" + Guid.NewGuid().ToString("N");
        const PipeOptions options = PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly;
        _toLua = new NamedPipeServerStream(prefix + "-in", PipeDirection.Out, 1, PipeTransmissionMode.Byte, options, 0, 65536);
        _fromLua = new NamedPipeServerStream(prefix + "-out", PipeDirection.In, 1, PipeTransmissionMode.Byte, options, 65536, 0);
        info.ArgumentList.Add(@"\\.\pipe\" + prefix + "-in");
        info.ArgumentList.Add(@"\\.\pipe\" + prefix + "-out");
        _ready = Task.WhenAll(_toLua.WaitForConnectionAsync(), _fromLua.WaitForConnectionAsync());
    }

    private async Task ExchangeBinary(Process process, int length)
    {
        Stream input = (Stream?)_toLua ?? process.StandardInput.BaseStream;
        Stream output = (Stream?)_fromLua ?? process.StandardOutput.BaseStream;
        if (_ready != null) await _ready.ConfigureAwait(false);
        await input.WriteAsync(_request.AsMemory(0, length)).ConfigureAwait(false);
        await output.ReadExactlyAsync(_response.AsMemory(0, length)).ConfigureAwait(false);
    }

    private void Fail(Exception ex)
    {
        Console.Error.WriteLine($"[Polar Owl] {_name}: {ex.Message} {_error}");
        Dispose();
    }

    public void Dispose()
    {
        var process = _process;
        _process = null;
        _toLua?.Dispose();
        _fromLua?.Dispose();
        if (_ready != null) _ = _ready.ContinueWith(t => { _ = t.Exception; }, TaskContinuationOptions.OnlyOnFaulted);
        if (process == null) return;
        if (_pending != null)
            _ = _pending.ContinueWith(t => { _ = t.Exception; }, TaskContinuationOptions.OnlyOnFaulted);
        try
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
        }
        catch (InvalidOperationException) { }
        catch (System.ComponentModel.Win32Exception ex) { Console.Error.WriteLine(ex.Message); }
        finally { process.Dispose(); }
    }
}
