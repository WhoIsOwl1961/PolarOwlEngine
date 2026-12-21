using System.Runtime.InteropServices;

namespace OwlEditor;

// OpenGL time queries are asynchronous. Never request a result until it is available,
// and never reuse a query whose previous result is still pending.
internal sealed unsafe class GpuTimer : IDisposable
{
    internal const int Capacity = 8;
    private const uint Elapsed = 0x88BF, Available = 0x8867, Result = 0x8866;
    private struct Slot
    {
        public uint Id;
        public long FrameId, Epoch;
        public bool Pending;
    }

    [DllImport("opengl32.dll", ExactSpelling = true)]
    private static extern nint wglGetProcAddress(string name);
    [DllImport("opengl32.dll", ExactSpelling = true)]
    private static extern nint wglGetCurrentContext();

    private delegate* unmanaged[Stdcall]<uint, uint, void> _begin;
    private delegate* unmanaged[Stdcall]<uint, void> _end;
    private delegate* unmanaged[Stdcall]<uint, uint, uint*, void> _available;
    private delegate* unmanaged[Stdcall]<uint, uint, ulong*, void> _get;
    private delegate* unmanaged[Stdcall]<int, uint*, void> _delete;
    private readonly Slot[] _slots = new Slot[Capacity];
    private int _active = -1, _next;
    private bool _initialized, _disposed;
    public int PendingCount { get; private set; }

    private static nint Address(string name)
    {
        nint ptr = wglGetProcAddress(name);
        return ptr == -1 || (nuint)ptr <= 3 ? 0 : ptr;
    }

    private void Initialize()
    {
        if (_initialized || _disposed || !OperatingSystem.IsWindows() || wglGetCurrentContext() == 0) return;
        _initialized = true;
        var gen = (delegate* unmanaged[Stdcall]<int, uint*, void>)Address("glGenQueries");
        _begin = (delegate* unmanaged[Stdcall]<uint, uint, void>)Address("glBeginQuery");
        _end = (delegate* unmanaged[Stdcall]<uint, void>)Address("glEndQuery");
        _available = (delegate* unmanaged[Stdcall]<uint, uint, uint*, void>)Address("glGetQueryObjectuiv");
        _get = (delegate* unmanaged[Stdcall]<uint, uint, ulong*, void>)Address("glGetQueryObjectui64v");
        _delete = (delegate* unmanaged[Stdcall]<int, uint*, void>)Address("glDeleteQueries");
        if (gen == null || _begin == null || _end == null || _available == null || _get == null || _delete == null)
            return;
        uint* ids = stackalloc uint[Capacity];
        new Span<uint>(ids, Capacity).Clear();
        gen(Capacity, ids);
        for (int i = 0; i < Capacity; i++) _slots[i].Id = ids[i];
    }

    // Stale epoch/frame results still retire their GL query, but never alter a new
    // capture or a frame that has already fallen out of the history.
    public void Poll(PerfHistory history, long epoch)
    {
        if (_disposed || PendingCount == 0) return;
        for (int i = 0; i < Capacity; i++)
        {
            ref Slot slot = ref _slots[i];
            if (!slot.Pending) continue;
            uint ready = 0;
            _available(slot.Id, Available, &ready);
            if (ready == 0) continue;
            ulong ns = 0;
            if (slot.Epoch == epoch)
            {
                _get(slot.Id, Result, &ns);
                history.TrySetGpu(slot.FrameId, slot.Epoch, ns / 1000000.0);
            }
            slot.Pending = false;
            PendingCount--;
        }
    }

    public bool Begin(long frameId, long epoch)
    {
        if (_disposed || _active != -1) return false;
        Initialize();
        for (int i = 0; i < Capacity; i++)
        {
            int index = (_next + i) % Capacity;
            ref Slot slot = ref _slots[index];
            if (slot.Id == 0 || slot.Pending) continue;
            slot.FrameId = frameId;
            slot.Epoch = epoch;
            _begin(Elapsed, slot.Id);
            _active = index;
            _next = (index + 1) % Capacity;
            return true;
        }
        // GPU backlog: leave this frame's sample null rather than blocking the CPU.
        return false;
    }

    public void End()
    {
        if (_active == -1) return;
        _end(Elapsed);
        _slots[_active].Pending = true;
        PendingCount++;
        _active = -1;
    }

    public void Dispose()
    {
        if (_disposed) return;
        End();
        _disposed = true;
        if (_delete != null)
        {
            uint* ids = stackalloc uint[Capacity];
            int count = 0;
            for (int i = 0; i < Capacity; i++)
                if (_slots[i].Id != 0) ids[count++] = _slots[i].Id;
            if (count > 0) _delete(count, ids);
        }
        PendingCount = 0;
    }
}
