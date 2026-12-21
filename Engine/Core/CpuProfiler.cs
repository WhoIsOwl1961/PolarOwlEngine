using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace Engine;

/// <summary>A named group of CPU scopes aggregated over one captured frame.</summary>
public readonly record struct CpuProfileEntry(string Name, string Category, double InclusiveMs, double ExclusiveMs, int Calls);

/// <summary>
/// Immutable snapshot of the scopes on the thread that called BeginFrame. Inclusive times contain children;
/// exclusive times can be summed. GC collection counts are process-wide, not attributed to this thread.
/// </summary>
public sealed class CpuProfileFrame
{
    internal CpuProfileFrame(CpuProfileEntry[] entries, double wallMs, double exclusiveMs,
        int gen0, int gen1, int gen2, int dropped, int unclosed, int physicsSteps, double physicsMs, int threadId)
    {
        Entries = Array.AsReadOnly(entries);
        WallMs = wallMs;
        TotalExclusiveMs = exclusiveMs;
        Gen0Collections = gen0;
        Gen1Collections = gen1;
        Gen2Collections = gen2;
        DroppedScopes = dropped;
        UnclosedScopes = unclosed;
        PhysicsSteps = physicsSteps;
        PhysicsMs = physicsMs;
        MainThreadId = threadId;
    }

    /// <summary>Top exclusive time first; includes the overflow bucket if used.</summary>
    public IReadOnlyList<CpuProfileEntry> Entries { get; }
    /// <summary>Elapsed time from BeginFrame to EndFrame, not necessarily the whole host frame.</summary>
    public double WallMs { get; }
    public double TotalExclusiveMs { get; }
    public double CapturedMs => TotalExclusiveMs;
    public int Gen0Collections { get; }
    public int Gen1Collections { get; }
    public int Gen2Collections { get; }
    /// <summary>Invocations folded into Other or too deep to record individually.</summary>
    public int DroppedScopes { get; }
    public int UnclosedScopes { get; }
    /// <summary>Completed physics steps and their sum, including physics event callbacks.</summary>
    public int PhysicsSteps { get; }
    public double PhysicsMs { get; }
    public int MainThreadId { get; }
}

/// <summary>
/// Opt-in, wall-clock CPU scopes for a single host thread. Inactive by default.
/// The host owns the frame boundaries; scopes on other threads are not captured automatically.
/// Keep using scopes synchronous on the host thread (do not hold them across await).
/// </summary>
public static class CpuProfiler
{
    public const int MaxEntries = 256;
    public const int MaxDepth = 128;
    private const int MaxLabelLength = 256;
    private const int MaxMethodsPerType = 64;
    private const string OverflowName = "Other.Scope limit";
    private static readonly double TickMs = 1000.0 / Stopwatch.Frequency;

    [ThreadStatic] private static Recorder? active;
    [ThreadStatic] private static Recorder? reusable;
    public static bool Enabled => active != null;

    /// <summary>Start a new capture, discarding an unfinished previous capture on this thread.</summary>
    public static void BeginFrame(bool enabled = true)
    {
        CancelFrame();
        if (!enabled) return;
        var recorder = reusable ??= new Recorder();
        recorder.Begin();
        active = recorder;
    }

    /// <summary>Discard the current capture without creating a snapshot. Stale scope handles are safe.</summary>
    public static void CancelFrame()
    {
        var recorder = active;
        active = null;
        recorder?.Clear();
    }

    public static CpuProfileFrame? EndFrame()
    {
        var recorder = active;
        active = null;
        return recorder?.Finish();
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static CpuScope Scope(string name)
    {
        var recorder = active;
        return recorder == null ? default : recorder.Push(name ?? "Other.Unnamed");
    }

    /// <summary>Record a callback under its actual runtime type; names are resolved only when enabled.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static CpuScope Scope(object owner, string methodName, string category = "Script")
    {
        var recorder = active;
        return recorder == null || owner == null ? default :
            recorder.Push(recorder.MethodName(owner.GetType(), category, methodName));
    }

    /// <summary>Time a delegate's actual declaring type and method (including closure methods).</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static CpuScope ScopeDelegate(Delegate callback)
    {
        var recorder = active;
        if (recorder == null) return default;
        var method = callback.Method;
        return recorder.Push(recorder.MethodName(method.DeclaringType ?? callback.GetType(), "Event", method.Name));
    }

    // Preserve multicast order and stop on the first exception; enumerate without allocating when enabled.
    internal static void InvokeEvent(Action? callback)
    {
        if (callback == null) return;
        if (!Enabled) { callback(); return; }
        foreach (var listener in Delegate.EnumerateInvocationList(callback))
        {
            using var scope = ScopeDelegate(listener);
            listener();
        }
    }

    internal static void InvokeEvent<T>(Action<T>? callback, T value)
    {
        if (callback == null) return;
        if (!Enabled) { callback(value); return; }
        foreach (var listener in Delegate.EnumerateInvocationList(callback))
        {
            using var scope = ScopeDelegate(listener);
            listener(value);
        }
    }

    internal static void RecordPhysicsStep(long ticks)
    {
        if (active is { } recorder)
        {
            recorder.PhysicsSteps++;
            recorder.PhysicsTicks += ticks;
        }
    }

    /// <summary>Value-type disposable: using var scope = CpuProfiler.Scope("Game.Update");</summary>
    public readonly struct CpuScope : IDisposable
    {
        private readonly Recorder? owner;
        private readonly long generation;
        private readonly int token;
        internal CpuScope(Recorder owner, long generation, int token)
        {
            this.owner = owner;
            this.generation = generation;
            this.token = token;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Dispose()
        {
            if (owner != null && ReferenceEquals(active, owner))
                owner.Pop(generation, token);
        }
    }

    internal sealed class Recorder
    {
        private struct Aggregate
        {
            internal string? Name;
            internal long Inclusive, Exclusive;
            internal int Calls;
        }
        private struct OpenScope
        {
            internal long Start, Children;
            internal int Slot, Token;
        }
        private sealed class TypeNames
        {
            internal readonly Dictionary<(string Category, string Method), string> Names = new();
        }

        // Weak keys: cached names are only strings, and cannot pin a collectible script assembly.
        private readonly ConditionalWeakTable<Type, TypeNames> typeNames = new();
        private readonly Dictionary<string, int> labels = new(MaxEntries, StringComparer.Ordinal);
        private readonly Aggregate[] aggregates = new Aggregate[MaxEntries];
        private readonly OpenScope[] stack = new OpenScope[MaxDepth];
        private long generation, begin;
        private int depth, nextToken, count, dropped, gen0, gen1, gen2;
        internal int PhysicsSteps;
        internal long PhysicsTicks;

        internal void Begin()
        {
            generation++;
            count = 1; // slot zero reserved for overflow
            aggregates[0].Name = OverflowName;
            gen0 = GC.CollectionCount(0);
            gen1 = GC.CollectionCount(1);
            gen2 = GC.CollectionCount(2);
            begin = Stopwatch.GetTimestamp();
        }

        internal string MethodName(Type type, string category, string method)
        {
            var names = typeNames.GetValue(type, static _ => new TypeNames()).Names;
            var key = (category, method);
            if (names.TryGetValue(key, out string? name)) return name;
            name = Limit(string.Concat(category, ".", type.FullName ?? type.Name, ".", method));
            // Also cap dynamic names per type; scripts can be unloaded via the weak table.
            if (names.Count < MaxMethodsPerType && category.Length <= MaxLabelLength && method.Length <= MaxLabelLength)
                names.Add(key, name);
            return name;
        }

        private static string Limit(string name) =>
            name.Length <= MaxLabelLength ? name : name[..(MaxLabelLength - 1)] + "…";

        private int GetSlot(string name)
        {
            if (labels.TryGetValue(name, out int slot)) return slot;
            if (count == MaxEntries)
            {
                dropped++;
                return 0;
            }
            slot = count++;
            labels.Add(name, slot);
            aggregates[slot].Name = name;
            return slot;
        }

        internal CpuScope Push(string name)
        {
            if (depth == MaxDepth)
            {
                dropped++;
                return default; // duration stays in nearest recorded ancestor's exclusive time
            }
            int slot = GetSlot(Limit(name));
            int token = ++nextToken;
            stack[depth++] = new OpenScope { Start = Stopwatch.GetTimestamp(), Slot = slot, Token = token };
            return new CpuScope(this, generation, token);
        }

        internal void Pop(long scopeGeneration, int token)
        {
            if (scopeGeneration != generation || depth == 0 || stack[depth - 1].Token != token)
                return; // stale/copy/out-of-order disposal; EndFrame closes an unfinished scope
            FinishTop(Stopwatch.GetTimestamp());
        }

        private void FinishTop(long now)
        {
            var scope = stack[--depth];
            long ticks = Math.Max(0, now - scope.Start);
            ref var aggregate = ref aggregates[scope.Slot];
            aggregate.Calls++;
            aggregate.Inclusive += ticks;
            aggregate.Exclusive += Math.Max(0, ticks - scope.Children);
            if (depth != 0) stack[depth - 1].Children += ticks;
        }

        internal CpuProfileFrame Finish()
        {
            long end = Stopwatch.GetTimestamp();
            // Capture process GC deltas before allocating the snapshot itself.
            int collections0 = GC.CollectionCount(0) - gen0;
            int collections1 = GC.CollectionCount(1) - gen1;
            int collections2 = GC.CollectionCount(2) - gen2;
            int unclosed = depth;
            while (depth > 0) FinishTop(end);
            var result = new CpuProfileEntry[count - (aggregates[0].Calls == 0 ? 1 : 0)];
            int index = 0;
            long totalExclusive = 0;
            for (int i = 0; i < count; i++)
            {
                ref var entry = ref aggregates[i];
                if (entry.Calls == 0) continue;
                totalExclusive += entry.Exclusive;
                string name = entry.Name!;
                result[index++] = new CpuProfileEntry(name, CategoryOf(name),
                    entry.Inclusive * TickMs, entry.Exclusive * TickMs, entry.Calls);
            }
            Array.Sort(result, static (a, b) => b.ExclusiveMs.CompareTo(a.ExclusiveMs));
            var snapshot = new CpuProfileFrame(result, (end - begin) * TickMs, totalExclusive * TickMs,
                collections0, collections1, collections2,
                dropped, unclosed, PhysicsSteps, PhysicsTicks * TickMs, Environment.CurrentManagedThreadId);
            Clear();
            return snapshot;
        }

        internal void Clear()
        {
            labels.Clear();
            Array.Clear(aggregates, 0, count);
            depth = nextToken = count = dropped = PhysicsSteps = 0;
            PhysicsTicks = 0;
        }

        private static string CategoryOf(string name)
        {
            if (name.StartsWith("Script.", StringComparison.Ordinal)) return "Script";
            if (name.StartsWith("Component.", StringComparison.Ordinal)) return "Component";
            if (name.StartsWith("Coroutine.", StringComparison.Ordinal)) return "Coroutine";
            if (name.StartsWith("Event.", StringComparison.Ordinal)) return "Event";
            if (name.StartsWith("Game.", StringComparison.Ordinal)) return "Game";
            if (name.StartsWith("Scene.", StringComparison.Ordinal)) return "Scene";
            if (name.StartsWith("Physics.", StringComparison.Ordinal)) return "Physics";
            if (name.StartsWith("Render.", StringComparison.Ordinal)) return "Render";
            if (name.StartsWith("UI.", StringComparison.Ordinal)) return "UI";
            if (name.StartsWith("Audio.", StringComparison.Ordinal)) return "Audio";
            if (name.StartsWith("Editor.", StringComparison.Ordinal)) return "Editor";
            if (name.StartsWith("Stress.", StringComparison.Ordinal)) return "Stress";
            return name.StartsWith("Other.", StringComparison.Ordinal) ? "Other" : "Custom";
        }
    }
}
