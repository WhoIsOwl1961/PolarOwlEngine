#nullable enable
using System.Collections;
using System.Diagnostics;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using Engine;
using Engine.Scenes;
using U = UnityEngine;

internal static class CpuProfilerTests
{
    internal static void Run(Action<bool, string> check)
    {
        Mechanics(check);
        ScriptCallbacks(check);
        CollectibleNames(check);
        Overhead(check);
    }

    private static void Busy(double ms)
    {
        long start = Stopwatch.GetTimestamp();
        while (Stopwatch.GetElapsedTime(start).TotalMilliseconds < ms) Thread.SpinWait(32);
    }

    private static CpuProfileEntry Entry(CpuProfileFrame frame, string name) =>
        frame.Entries.Single(entry => entry.Name == name);

    private static CpuProfileEntry BySuffix(CpuProfileFrame frame, string suffix, string category) =>
        frame.Entries.Single(entry => entry.Category == category && entry.Name.EndsWith(suffix, StringComparison.Ordinal));

    private static void Mechanics(Action<bool, string> check)
    {
        CpuProfiler.BeginFrame(false);
        using (CpuProfiler.Scope("Disabled")) { }
        check(!CpuProfiler.Enabled && CpuProfiler.EndFrame() is null, "CPU profiler defaults to disabled/no snapshot");

        CpuProfiler.BeginFrame();
        using (CpuProfiler.Scope("Test.Parent"))
        {
            Busy(1);
            using (CpuProfiler.Scope("Test.Child")) Busy(2);
            using (CpuProfiler.Scope("Test.Child")) Busy(2);
            Busy(1);
        }
        var nested = CpuProfiler.EndFrame()!;
        var parent = Entry(nested, "Test.Parent");
        var child = Entry(nested, "Test.Child");
        check(parent.Calls == 1 && child.Calls == 2 && child.InclusiveMs >= 3.9 &&
              Math.Abs(parent.InclusiveMs - parent.ExclusiveMs - child.InclusiveMs) < .02,
            "CPU nesting inclusive/exclusive and aggregated calls");
        check(Math.Abs(nested.TotalExclusiveMs - parent.InclusiveMs) < .02 &&
              nested.WallMs >= nested.TotalExclusiveMs && nested.UnclosedScopes == 0,
            "CPU exclusive sum is non-overlapping captured time");

        CpuProfiler.BeginFrame();
        try { using var profile = CpuProfiler.Scope("Test.Throws"); throw new InvalidOperationException("test"); }
        catch (InvalidOperationException) { }
        check(CpuProfiler.EndFrame()!.UnclosedScopes == 0, "CPU using closes on exceptions");

        CpuProfiler.BeginFrame();
        var stale = CpuProfiler.Scope("Old");
        CpuProfiler.BeginFrame();
        stale.Dispose();
        var current = CpuProfiler.Scope("Current");
        var open = CpuProfiler.EndFrame()!;
        current.Dispose();
        check(open.UnclosedScopes == 1 && open.Entries.Count == 1 && open.Entries[0].Name == "Current",
            "CPU unfinished frame is replaced, stale handles harmless, open scope marked");
        CpuProfiler.BeginFrame();
        using (CpuProfiler.Scope("Canceled")) { }
        CpuProfiler.CancelFrame();
        check(CpuProfiler.EndFrame() is null && !CpuProfiler.Enabled, "CPU canceled capture does not leak data");

        CpuProfiler.BeginFrame();
        int n = CpuProfiler.MaxEntries + 50;
        for (int i = 0; i < n; i++)
            using (CpuProfiler.Scope("Name." + i)) { }
        var capped = CpuProfiler.EndFrame()!;
        check(capped.Entries.Count == CpuProfiler.MaxEntries &&
              capped.Entries.Sum(x => x.Calls) == n && capped.DroppedScopes == 51 &&
              capped.Entries.Single(x => x.Category == "Other").Calls == 51,
            "CPU unique label cap folds additional scope time into Other");

        static void Deep(int n)
        {
            if (n == 0) return;
            using var scope = CpuProfiler.Scope("Test.Depth");
            Deep(n - 1);
        }
        CpuProfiler.BeginFrame();
        Deep(CpuProfiler.MaxDepth + 8);
        var deep = CpuProfiler.EndFrame()!;
        check(deep.DroppedScopes == 8 && deep.UnclosedScopes == 0 &&
              Entry(deep, "Test.Depth").Calls == CpuProfiler.MaxDepth &&
              deep.TotalExclusiveMs <= deep.WallMs,
            "CPU depth cap preserves ancestor timing");

        CpuProfiler.BeginFrame();
        int hostId = Environment.CurrentManagedThreadId;
        bool workerEnabled = Task.Run(() =>
        {
            using var profile = CpuProfiler.Scope("Worker");
            return CpuProfiler.Enabled;
        }).GetAwaiter().GetResult();
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: false);
        var thread = CpuProfiler.EndFrame()!;
        check(!workerEnabled && thread.MainThreadId == hostId && thread.Entries.Count == 0,
            "CPU recorder is confined to the initiating thread");
        check(thread.Gen0Collections >= 1 && thread.Gen1Collections >= 1 && thread.Gen2Collections >= 1,
            "CPU GC deltas reflect process collections even without scopes");
    }

    private sealed class ProfileGame(GameConfig config) : Game(config) { }

    private sealed class FastComponent : Engine.Scenes.Component
    {
        public int FixedCalls;
        protected override void Update(float dt) { }
        protected override void FixedUpdate(float dt) => FixedCalls++;
        protected override void LateUpdate(float dt) { }
    }

    public sealed class SlowBehaviour : U.MonoBehaviour
    {
        private new IEnumerator Start()
        {
            yield return null;
        }
        private void Update() => Busy(14);
        private void FixedUpdate() { }
        private void LateUpdate() { }
        public void ClickProbe() => Busy(1);
        public void NativeClickProbe() => Busy(.5);
        public void SecondNativeClickProbe() { }
    }

    private static void CallPrivate(object target, Type owner, string method, params object[] args) =>
        owner.GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(target, args);

    private static void ScriptCallbacks(Action<bool, string> check)
    {
        var config = new GameConfig { FixedStep = .01, SaveFolder = "profile-regression-" + Guid.NewGuid().ToString("N") };
        typeof(GameConfig).GetProperty("IsEditorPlay", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!
            .SetValue(config, true);
        var game = new ProfileGame(config);
        var scene = new Scene();
        U.UnityRuntime.Attach(game, typeof(CpuProfilerTests).Assembly);
        try
        {
            game.LoadScene(scene);
            CallPrivate(game, typeof(Game), "ApplyPendingScene");
            var native = scene.CreateGameObject("fast probe").AddComponent(new FastComponent());
            var slow = new U.GameObject("slow probe").AddComponent<SlowBehaviour>();
            _ = scene.Physics;
            var clicked = new U.Events.UnityEvent();
            clicked.AddListener(slow.ClickProbe);
            var nativeButton = new Engine.UI.Button("probe", slow.NativeClickProbe);
            nativeButton.Clicked += slow.SecondNativeClickProbe;

            CpuProfiler.BeginFrame();
            CallPrivate(game, typeof(Game), "AdvanceSimulation", .035, 0.0);
            clicked.Invoke();
            nativeButton.Click();
            var snap = CpuProfiler.EndFrame()!;
            var slowUpdate = BySuffix(snap, "SlowBehaviour.Update", "Script");
            var wrapper = BySuffix(snap, "SlowBehaviour.Update", "Component");
            var fast = BySuffix(snap, "FastComponent.Update", "Component");
            check(slowUpdate.Calls == 1 && slowUpdate.ExclusiveMs >= 13.9 &&
                  wrapper.InclusiveMs >= slowUpdate.InclusiveMs && wrapper.ExclusiveMs < wrapper.InclusiveMs &&
                  fast.Calls == 1 && fast.ExclusiveMs < slowUpdate.ExclusiveMs,
                "CPU real scene identifies 14ms MonoBehaviour.Update instead of fast component");
            check(BySuffix(snap, "SlowBehaviour.FixedUpdate", "Script").Calls == native.FixedCalls &&
                  BySuffix(snap, "SlowBehaviour.LateUpdate", "Script").Calls == 1 &&
                  native.FixedCalls >= 2,
                "CPU actual fixed/update/late callbacks attributed by type");
            check(snap.PhysicsSteps == native.FixedCalls &&
                  snap.PhysicsMs > 0 && Entry(snap, "Physics.Step").Calls == native.FixedCalls,
                "CPU physics accumulates all completed steps in current frame");
            check(snap.Entries.Any(e => e.Category == "Coroutine" && e.Name.Contains("SlowBehaviour") &&
                    e.Name.EndsWith(".MoveNext", StringComparison.Ordinal)),
                "CPU coroutine MoveNext attributed to actual iterator");
            check(BySuffix(snap, "SlowBehaviour.ClickProbe", "Event").InclusiveMs >= .9,
                "CPU Unity event attributed to listener method");
            check(BySuffix(snap, "SlowBehaviour.NativeClickProbe", "Event").InclusiveMs >= .4 &&
                  BySuffix(snap, "SlowBehaviour.SecondNativeClickProbe", "Event").Calls == 1,
                "CPU native UI multicast listeners attributed separately");
            check(snap.UnclosedScopes == 0 && snap.DroppedScopes == 0 &&
                  snap.TotalExclusiveMs <= snap.WallMs,
                "CPU real scene capture leaves no open scopes or dropped time");
            Console.WriteLine($"CPU diagnostic synthetic: {slowUpdate.Name} {slowUpdate.ExclusiveMs:F3} ms; fast {fast.ExclusiveMs:F4} ms; physics {snap.PhysicsMs:F3} ms ({snap.PhysicsSteps} steps)");
        }
        finally
        {
            CpuProfiler.CancelFrame();
            try { CallPrivate(game, typeof(Game), "UnloadScene"); }
            finally { U.UnityRuntime.Detach(game); }
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference CaptureCollectible(out CpuProfileFrame snapshot)
    {
        var assembly = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName("ProfilerCollectible"), AssemblyBuilderAccess.RunAndCollect);
        var type = assembly.DefineDynamicModule("Test").DefineType("CollectibleProfiler.Script").CreateType()!;
        var obj = Activator.CreateInstance(type)!;
        CpuProfiler.BeginFrame();
        using (CpuProfiler.Scope(obj, "Update")) { }
        snapshot = CpuProfiler.EndFrame()!;
        return new WeakReference(type);
    }

    private static void CollectibleNames(Action<bool, string> check)
    {
        WeakReference reference = CaptureCollectible(out var snapshot);
        for (int i = 0; i < 10 && reference.IsAlive; i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
        }
        check(!reference.IsAlive && snapshot.Entries.Single().Name == "Script.CollectibleProfiler.Script.Update",
            "CPU profiler label cache and retained snapshots do not pin collectible types");
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void ScopeLoop(object marker, int count)
    {
        for (int i = 0; i < count; i++)
        {
            using var scope = CpuProfiler.Scope("Bench.Static");
            using var typed = CpuProfiler.Scope(marker, "Update");
        }
    }

    private static void Overhead(Action<bool, string> check)
    {
        var marker = new object();
        const int n = 200000;
        CpuProfiler.BeginFrame(false);
        ScopeLoop(marker, 10000);
        CpuProfiler.BeginFrame();
        ScopeLoop(marker, 10000);
        _ = CpuProfiler.EndFrame();
        CpuProfiler.BeginFrame(false);
        long bytesBefore = GC.GetAllocatedBytesForCurrentThread();
        long start = Stopwatch.GetTimestamp();
        ScopeLoop(marker, n);
        double disabledMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        long disabledBytes = GC.GetAllocatedBytesForCurrentThread() - bytesBefore;
        CpuProfiler.BeginFrame();
        bytesBefore = GC.GetAllocatedBytesForCurrentThread();
        start = Stopwatch.GetTimestamp();
        ScopeLoop(marker, n);
        double enabledMs = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        long enabledBytes = GC.GetAllocatedBytesForCurrentThread() - bytesBefore;
        var snap = CpuProfiler.EndFrame()!;
        check(disabledBytes == 0, "CPU disabled scope loop has no allocations");
        check(enabledBytes == 0 && snap.Entries.Sum(x => x.Calls) == n * 2,
            "CPU warmed enabled scopes aggregate without per-call allocations");
        Console.WriteLine($"CPU overhead ({n * 2:N0} scope calls): off {disabledMs:F3} ms / {disabledBytes} B; on {enabledMs:F3} ms / {enabledBytes} B; extra {(enabledMs-disabledMs)*1e6/(n*2):F1} ns/scope (excluding snapshot)");
    }
}
