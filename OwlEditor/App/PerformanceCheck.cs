using Engine.Graphics;
using Engine;
using Engine.Scenes;
using System.Diagnostics;

namespace OwlEditor;

internal static class PerformanceCheck
{
    internal static void Run(SpriteBatch sprites)
    {
        var world = new Scene3D();
        var old = world.Add(Mesh3D.Cube, default, new(1), Color.Blue);
        old.Visible = false;
        old.LowDetailMesh = Mesh3D.Plane;
        if (!world.Recycle(old) || world.Recycle(old)) throw new Exception("Invalid recycle");
        var fresh = world.Add(Mesh3D.Plane, default, new(2), Color.Gold);
        if (old != fresh || !fresh.Visible || fresh.LowDetailMesh != null || fresh.Mesh != Mesh3D.Plane)
            throw new Exception("Invalid pooled mesh");
        CheckHistory();
        CheckQueryRing();
        CheckCpuDetailHistory();
        int[] lodCounts = [8_192, 12_288, 16_384, 40_960, 65_536, 81_920, 1_000_000];
        Require(StressScene.AdaptiveMillion - StressScene.FirstLod == lodCounts.Length &&
            StressScene.Labels[StressScene.ClassicMillion] == "3D · 1 000 000 LOD", "original LOD loads plus adaptive million");
        long before = PerfFrame.EstimatedBytes;
        using (var target = new RenderTarget())
        {
            for (int kind=0; kind<StressScene.Labels.Length; kind++)
            {
                using var scene = new StressScene(kind,kind == 0 ? 3 : 0);
                for (int i = 0; i < StressScene.Warmup + 3; i++)
                {
                    bool detail = kind == 0 && i == StressScene.Warmup + 2;
                    if (detail) CpuProfiler.BeginFrame();
                    scene.Step(sprites, target, deferCompletion: true);
                    scene.CompleteFrame(10 + i, 2, 0, detail ? CpuProfiler.EndFrame() : null);
                }
                var h = scene.History;
                if (kind == StressScene.AdaptiveMillion)
                {
                    Require(h[0].Geometry is { Visible: 1_000_000, Culled: 0, Lod4: 1_000_000, CacheHit: true,
                        UploadBytes: 0, SourceTriangles: 960_000_000, DrawnTriangles: 2_000_000 } &&
                        h[0].Triangles == 2_000_000 && h[0].Objects == 1_000_000, "one million cached sphere impostors");
                }
                else if (kind >= StressScene.FirstLod)
                {
                    int count = lodCounts[kind - StressScene.FirstLod];
                    // Sphere(12,6) has 120 triangles. A clipped grid or wrong LOD breaks this invariant.
                    Require(h[0].Objects == count && h[0].Sprites == 0 && h[0].Triangles == 120L * count &&
                        scene.ReducedObjects == count && scene.CulledObjects == 0 &&
                        h[0].Geometry is { CacheHit: false } g && g.Lod1 == count && g.UploadBytes == count*80L &&
                        StressScene.Labels[kind].Replace(" ", "") == $"3D·{count}LOD", $"{count} visible LOD spheres");
                }
                if ((kind >= 6 && h[0].Calls != 1) ||
                    (kind == 9 && h[0].Sprites != 20000) ||
                    h.Count != 3 || h[0].FrameId != StressScene.Warmup + 3 || h[0].Ms != 32 || h[2].Ms != 30 || h[0].Swap != 2 ||
                    h[0].Scope != "stress-editor-loop" || h[0].Calls < 1 || h[0].Triangles <= 0 ||
                    (kind==4 && h[0].Bodies != 2000) || (kind==3 && h[0].Sprites != 100000))
                    throw new Exception("Invalid counters: "+StressScene.Labels[kind]);
                if (kind == 0) Require(h.CpuDetailSamples == 1 && h[0].Detail is { } captured &&
                    captured.Entries.Any(e => e.Name == "Editor.Stress.Update"), "same stress frame CPU snapshot");
                if (scene.Result("check").Split(',').Length != StressScene.Header.Split(',').Length ||
                    h.Rows().Select(row => row.Split(',').Length).Distinct().Count() != 1)
                    throw new Exception($"Stress CSV column count: {kind}");
                Console.WriteLine($"PASS {kind}  {h[0].Csv}");
            }
        }
        if (PerfFrame.EstimatedBytes != before) throw new Exception("Unreleased textures");
        Console.WriteLine("PASS statistics and resource cleanup");
    }

    private static void Require(bool condition, string description)
    {
        if (!condition) throw new Exception("Invalid profiler history: " + description);
        Console.WriteLine("PASS " + description);
    }

    private static PerfFrame Frame(double ms, long id = 0, long epoch = 0, double? gpu = null) =>
        new(ms, 1, 2, gpu, 64, 1, 2, 4, 3, 0, 0, 100, 200, id, epoch, 0, 0, "test", 1280, 720);

    private static void CheckQueryRing()
    {
        using var timer = new GpuTimer();
        if (!timer.Begin(1, 1))
        {
            Console.WriteLine("SKIP GPU query ring: timer queries unavailable");
            return;
        }
        timer.End();
        for (int i = 2; i <= GpuTimer.Capacity; i++)
        {
            if (!timer.Begin(i, 1)) throw new Exception("GPU ring saturated too early");
            timer.End();
        }
        Require(timer.PendingCount == GpuTimer.Capacity &&
            !timer.Begin(GpuTimer.Capacity + 1, 1), "GPU query ring saturation: leave unmeasured frame null");
        timer.Dispose();
        timer.Dispose();
        Require(timer.PendingCount == 0, "safe disposal of pending GPU queries");
    }
    private static void CheckHistory()
    {
        var series = new PerfHistory();
        for (int i = 0; i < 100; i++) series.Add(Frame(i == 0 ? 50 : 10, i + 1, 1));
        series.Summarize();
        Require(series.Low == 20 && Math.Abs(series.Mean - 10.4) < .001 && series.Rows().Count() == 101 &&
            series.P95 == 10 && series.P99 == 10 && series.Cpu == 3 && series.Alloc == 64,
            "frame statistics and percentiles");
        Require(series.Gpu == null && series.GpuSamples == 0, "no invented GPU sample");
        Require(series.TrySetGpu(1, 1, 50) && series.TrySetGpu(100, 1, 10) &&
            series[99].Gpu == 50 && series[0].Gpu == 10 && series.Gpu == 30 && series.GpuSamples == 2,
            "late GPU mapped to original frame");
        Require(series.TrySetGpu(100, 1, 20) && series.Gpu == 35 && series.GpuSamples == 2,
            "replacement does not double-count GPU");
        Require(!series.TrySetGpu(100, 2, 5) && !series.TrySetGpu(100, 1, double.NaN) &&
            !series.TrySetGpu(100, 1, -1) && series[0].Gpu == 20,
            "wrong epoch and invalid GPU ignored");
        var csv = series.Rows().ToArray();
        Require(csv[0].StartsWith("frame_ms,update_ms,render_cpu_ms,gpu_ms,") &&
            csv[0].Split(',').Length == csv[1].Split(',').Length &&
            csv[0].Split(',')[21] == "capture_gpu_samples" && csv[0].Split(',')[22] == "capture_frames" &&
            csv[^1].Split(',').Skip(20).Take(4).SequenceEqual(new[] { "1", "2", "100", "0" }), "CSV column compatibility and coverage");
        series.Clear();
        Require(series.Count == 0 && series.Mean == 0 && series.Worst == 0 && series.Low == 0 &&
            series.GpuSamples == 0 && !series.TrySetGpu(1, 1, 2), "clear and pending epoch expiry");
        for (int i = 1; i <= 15; i++) series.Add(Frame(10, i, 2));
        series.Add(Frame(100, 16, 2));
        Require(series.Worst == 100 && Math.Abs(series.Mean - 15.625) < .001, "immediate peak and mean");
        Require(!series.TrySetGpu(1, 1, 3) && series.TrySetGpu(1, 2, 3), "new epoch protects reused frame IDs");
        for (int i = 17; i <= 1216; i++) series.Add(Frame(10, i, 2));
        Require(series.Count == 1200 && series[1199].FrameId == 17 && series[0].FrameId == 1216 &&
            series.Worst == 10 && series.Mean == 10 && series.GpuSamples == 0 &&
            !series.TrySetGpu(16, 2, 100), "ring eviction, peak expiry and delayed results");
        series.Clear();
        for (int i = 1; i <= 2500; i++)
            series.Add(Frame(2501 - i, i, 3));
        Require(series.Count == 1200 && series.Worst == 1200 && series.Mean == 600.5 &&
            series.P95 == 1140 && series.P99 == 1188, "monotone queue wraparound");
        series.Clear();
        series.Add(Frame(double.NaN)); series.Add(Frame(double.PositiveInfinity)); series.Add(Frame(0));
        Require(series.Count == 0, "invalid frame durations rejected");
        series.Add(Frame(10) with { Update = double.NaN, Gpu = double.PositiveInfinity, Alloc = -1, Calls = -1 });
        Require(series.Count == 1 && series[0].Update == null && series[0].Gpu == null &&
            series[0].Alloc == null && series[0].Calls == null && series[0].Render == 2 &&
            series.RenderMean == 2 && series.Cpu == null && series.Alloc == null,
            "invalid auxiliary values ignored without losing valid phases");
    }

    private sealed class CpuProbeGame : Game
    {
        public CpuProbeGame() : base(new GameConfig { IsEditorPlay = true, SaveFolder = "cpu-detail-check-" + Guid.NewGuid().ToString("N") }) { }
    }

    private sealed class SlowCpuProbe : Component
    {
        public SlowCpuProbe() { }
        public double DelayMs;
        protected internal override void Update(float dt)
        {
            long start = Stopwatch.GetTimestamp();
            while (Stopwatch.GetElapsedTime(start).TotalMilliseconds < DelayMs) Thread.SpinWait(32);
        }
    }

    private static void CheckCpuDetailHistory()
    {
        // Real scene component dispatch, no game window, no reads/writes of a user profile.
        var game = new CpuProbeGame();
        var scene = new Scene();
        var slow = scene.CreateGameObject().AddComponent<SlowCpuProbe>();
        game.LoadScene(scene);
        game.ApplyPendingScene();
        double accumulator = 0;
        try
        {
            CpuProfiler.BeginFrame();
            using (CpuProfiler.Scope("Editor.Game.Update")) game.AdvanceSimulation(.016, ref accumulator);
            CpuProfiler.EndFrame(); // warm JIT and recorder
            slow.DelayMs = 12;
            long frameStart = Stopwatch.GetTimestamp();
            long bytes = GC.GetAllocatedBytesForCurrentThread();
            CpuProfiler.BeginFrame();
            using (CpuProfiler.Scope("Editor.Game.Update")) game.AdvanceSimulation(.016, ref accumulator);
            using (CpuProfiler.Scope("Script.quoted,\"name\"")) { }
            long allocated = GC.GetAllocatedBytesForCurrentThread() - bytes;
            var detail = CpuProfiler.EndFrame()!;
            double wall = Stopwatch.GetElapsedTime(frameStart).TotalMilliseconds;
            var entry = detail.Entries.FirstOrDefault(e => e.Name.Contains(nameof(SlowCpuProbe)) && e.Name.EndsWith(".Update"));
            Require(entry.Calls == 1 && entry.ExclusiveMs >= 10 && entry.InclusiveMs >= entry.ExclusiveMs &&
                detail.Entries[0].Name == entry.Name && detail.TotalExclusiveMs <= detail.WallMs + .001,
                $"slow real component: {entry.Name}, {entry.ExclusiveMs:F3} ms self, total {detail.TotalExclusiveMs:F3} ms");
            var h = new PerfHistory();
            h.Add(Frame(5, 1, 7));
            h.Add(Frame(wall, 2, 7) with { Detail = detail, DetailAllocated = allocated });
            var selection = new PerfSelection();
            selection.Select(h, h.WorstAge());
            Require(h[selection.ResolveAge(h)].FrameId == 2 && h.CpuDetailSamples == 1 &&
                ReferenceEquals(h[0].Detail, detail) && h[0].UnattributedWall >= 0, "detail snapshot and worst frame associated");
            h.Add(Frame(2, 3, 7));
            Require(selection.ResolveAge(h) == 1 && h[1].FrameId == 2 && ReferenceEquals(h[1].Detail, detail),
                "pinned frame does not drift as ring advances");
            Require(PerfSelection.GraphAge(.1f, 4, 3) == 0 && PerfSelection.GraphAge(4.1f, 4, 3) == 1 &&
                PerfSelection.GraphAge(13, 4, 3) == -1, "graph hit testing");
            var frames = h.Rows().ToArray();
            var scopes = h.CpuRows().ToArray();
            Require(frames[0].Contains("cpu_top_scope") && frames[2].Contains(entry.Name) &&
                scopes.Any(row => row.StartsWith("2,7,") && row.Contains(entry.Name)) &&
                scopes.Any(row => row.Contains("\"Script.quoted,\"\"name\"\"\"")),
                "frame CSV and linked CPU scopes CSV, quoted labels");
            Require(h.TrySetGpu(2, 7, .8) && ReferenceEquals(h[1].Detail, detail),
                "late GPU update preserves CPU snapshot");
            for (int id = 4; id < PerfHistory.Capacity + 4; id++) h.Add(Frame(1, id, 7));
            Require(selection.ResolveAge(h) == 0 && selection.Expired && h.CpuDetailSamples == 0 &&
                h.CpuRows().Count() == 1, "selected frame expiry releases bounded CPU snapshot");
            h.Clear();
            h.Add(Frame(1, 2, 8));
            Require(h.CpuDetailSamples == 0 && h[0].Detail == null, "reset/new epoch does not inherit old detail");
            h.Add(Frame(wall, 3, 8) with { Detail = detail });
            Require(h.DropOldestCpuDetails(1) == 1 && h.Count == 2 && h.CpuDetailSamples == 0 &&
                h[0].Detail == null, "stress CPU detail budget retains ordinary frames");

            CpuProfiler.BeginFrame();
            using (CpuProfiler.Scope("Test.GC")) GC.Collect(0, GCCollectionMode.Forced, blocking: true, compacting: false);
            var gc = CpuProfiler.EndFrame()!;
            Require(gc.Gen0Collections >= 1, "process GC delta captured");
            CpuProfiler.BeginFrame();
            for (int i = 0; i < CpuProfiler.MaxEntries + 20; i++)
                using (CpuProfiler.Scope("Test.Overflow." + i)) { }
            var overflow = CpuProfiler.EndFrame()!;
            Require(overflow.DroppedScopes > 0 && overflow.Entries.Count <= CpuProfiler.MaxEntries,
                "CPU label limit reports dropped/overflow scopes");
            CpuProfiler.BeginFrame();
            var stale = CpuProfiler.Scope("Test.OldEpoch");
            CpuProfiler.CancelFrame();
            CpuProfiler.BeginFrame();
            using (CpuProfiler.Scope("Test.NewEpoch")) { }
            stale.Dispose();
            var resumed = CpuProfiler.EndFrame()!;
            Require(resumed.Entries.All(e => e.Name != "Test.OldEpoch") && resumed.UnclosedScopes == 0,
                "cancel/freeze/resume drops stale scopes");
        }
        finally
        {
            CpuProfiler.CancelFrame();
            game.UnloadScene();
        }
    }
}
