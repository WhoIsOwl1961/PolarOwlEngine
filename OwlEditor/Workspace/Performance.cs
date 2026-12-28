using System.Text;
using Engine;
using Engine.Graphics;

namespace OwlEditor;

// Snapshot values, not the renderer or its reusable counters. Selected frames survive scene unload.
internal readonly record struct RenderStats(int Full, int Lod1, int Lod2, int Lod3, int Lod4,
    int Culled, long SourceTriangles, long DrawnTriangles, long UploadBytes, bool CacheHit)
{
    public int Visible => Full + Lod1 + Lod2 + Lod3 + Lod4;
    public static RenderStats? Capture(Renderer3D? renderer)
    {
        if (renderer == null) return null;
        var counts = renderer.LodCounts;
        return new(counts[0], counts[1], counts[2], counts[3], counts[4], renderer.Culled,
            renderer.SourceTriangles, renderer.LastTriangles, renderer.LastUploadBytes, renderer.StaticCacheHit);
    }

    public const string Header = "visible_3d,culled_3d,lod0,lod1,lod2,lod3,lod4,source_triangles_3d,drawn_triangles_3d,instance_upload_bytes,static_cache_hit";
    public static string Csv(RenderStats? stats) => stats is { } s ?
        FormattableString.Invariant($"{s.Visible},{s.Culled},{s.Full},{s.Lod1},{s.Lod2},{s.Lod3},{s.Lod4},{s.SourceTriangles},{s.DrawnTriangles},{s.UploadBytes},{(s.CacheHit ? 1 : 0)}") :
        ",,,,,,,,,,";
}

// Preserve the original CSV columns in their original order; append the capture metadata.
internal readonly record struct PerfFrame(double Ms, double? Update, double? Render, double? Gpu,
    long? Alloc, long? Calls, int? Sprites, long? Triangles, int? Objects, int? Bodies, double? Physics,
    long? Ram, long? Graphics, long FrameId = 0, long Epoch = 0, double? Swap = null,
    double? BackgroundWait = null, string Scope = "", int Width = 0, int Height = 0, CpuProfileFrame? Detail = null,
    long? DetailAllocated = null, RenderStats? Geometry = null)
{
    internal static long EstimatedBytes => Texture.LiveBytes + RenderTarget.LiveBytes;
    internal static string Header => "frame_ms,update_ms,render_cpu_ms,gpu_ms,allocated_bytes,draw_calls,sprites,triangles,objects,bodies,physics_last_ms,working_set_bytes,texture_target_bytes,frame_id,epoch,swap_ms,background_wait_ms,capture_scope,width,height,gpu_measured";
    internal string Csv => FormattableString.Invariant($"{Ms:F4},{Update:F4},{Render:F4},{Gpu:F4},{Alloc},{Calls},{Sprites},{Triangles},{Objects},{Bodies},{Physics:F4},{Ram},{Graphics},{FrameId},{Epoch},{Swap:F4},{BackgroundWait:F4},{Scope},{Width},{Height},{(Gpu.HasValue ? 1 : 0)}");

    // CPU scope times are elapsed main-thread measurements, not GPU work or
    // hardware CPU cycles. Explicit swap/sleep is not counted as scoped work.
    internal double? UnattributedWall => Detail is { } d && Swap is double swap && BackgroundWait is double wait
        ? Math.Max(0, Ms - swap - wait - d.TotalExclusiveMs) : null;

    internal static string CsvField(string? value) => string.IsNullOrEmpty(value) ? "" :
        value.IndexOfAny([',', '"', '\r', '\n']) < 0 ? value : "\"" + value.Replace("\"", "\"\"") + "\"";

    internal const string DetailHeader = "cpu_detail_measured,cpu_scope_exclusive_ms,cpu_unattributed_wall_ms,cpu_top_scope,cpu_top_category,cpu_top_exclusive_ms,cpu_top_calls,cpu_thread_allocated_bytes,gc_gen0,gc_gen1,gc_gen2,cpu_dropped_scopes,cpu_unclosed_scopes,physics_steps,physics_total_ms,cpu_main_thread_id";
    internal string DetailCsv
    {
        get
        {
            if (Detail is not { } d) return "0" + new string(',', 15);
            string? topName = null, topCategory = null;
            double? topMs = null;
            int? topCalls = null;
            foreach (var e in d.Entries)
            {
                if (topMs.HasValue && e.ExclusiveMs <= topMs.Value) continue;
                topName = e.Name; topCategory = e.Category; topMs = e.ExclusiveMs; topCalls = e.Calls;
            }
            return FormattableString.Invariant($"1,{d.TotalExclusiveMs:F4},{UnattributedWall:F4},{CsvField(topName)},{CsvField(topCategory)},{topMs:F4},{topCalls},{DetailAllocated},{d.Gen0Collections},{d.Gen1Collections},{d.Gen2Collections},{d.DroppedScopes},{d.UnclosedScopes},{d.PhysicsSteps},{d.PhysicsMs:F4},{d.MainThreadId}");
        }
    }

    internal static double? Valid(double? value) => value is double d && double.IsFinite(d) && d >= 0 ? d : null;
    private static long? Valid(long? value) => value >= 0 ? value : null;
    private static int? Valid(int? value) => value >= 0 ? value : null;
    internal PerfFrame Sanitized() => this with
    {
        Update = Valid(Update), Render = Valid(Render), Gpu = Valid(Gpu),
        Physics = Valid(Physics), Swap = Valid(Swap), BackgroundWait = Valid(BackgroundWait),
        Alloc = Valid(Alloc), Calls = Valid(Calls), Sprites = Valid(Sprites), Triangles = Valid(Triangles),
        Objects = Valid(Objects), Bodies = Valid(Bodies), Ram = Valid(Ram), Graphics = Valid(Graphics), DetailAllocated = Detail == null ? null : Valid(DetailAllocated)
    };
}

internal sealed class PerfHistory
{
    internal const int Capacity = 1200;
    private static long s_identity;
    internal long Identity { get; } = Interlocked.Increment(ref s_identity);
    private readonly PerfFrame[] frames = new PerfFrame[Capacity];
    private readonly double[] sorted = new double[Capacity];
    // A monotone queue maintains the exact rolling maximum without rescanning the ring.
    private readonly (long Sequence, double Ms)[] peaks = new (long, double)[Capacity];
    private int next, peakHead, peakCount, cpuSamples, updateSamples, renderSamples, allocSamples, swapSamples, waitSamples;
    private long sequence;
    private double total, cpu, update, render, alloc, gpu, swap, wait, low, p95, p99;
    private bool tailDirty;
    public int Count { get; private set; }
    public int GpuSamples { get; private set; }
    public int CpuDetailSamples { get; private set; }
    public double Mean => Count == 0 ? 0 : total / Count;
    public double Fps => Mean > 0 ? 1000 / Mean : 0;
    public double Worst => peakCount == 0 ? 0 : peaks[peakHead].Ms;
    public double? Cpu => Average(cpu, cpuSamples);
    public double? UpdateMean => Average(update, updateSamples);
    public double? RenderMean => Average(render, renderSamples);
    public double? Alloc => Average(alloc, allocSamples);
    public double? Gpu => Average(gpu, GpuSamples);
    public double? Swap => Average(swap, swapSamples);
    public double? BackgroundWait => Average(wait, waitSamples);
    public double Low { get { Summarize(); return low; } }
    public double P95 { get { Summarize(); return p95; } }
    public double P99 { get { Summarize(); return p99; } }
    private static double? Average(double sum, int samples) => samples == 0 ? null : Math.Max(0, sum / samples);

    public PerfFrame this[int age] => (uint)age < (uint)Count
        ? frames[(next - age - 1 + Capacity) % Capacity]
        : throw new ArgumentOutOfRangeException(nameof(age));

    private static void Accumulate(ref double sum, ref int count, double? value, int sign)
    {
        if (value is not double d) return;
        sum += d * sign;
        count += sign;
        if (count == 0) sum = 0;
    }

    private void AccumulateGpu(double? value, int sign)
    {
        if (value is not double d) return;
        gpu += d * sign;
        GpuSamples += sign;
        if (GpuSamples == 0) gpu = 0;
    }

    private void Accumulate(PerfFrame f, int sign)
    {
        total += f.Ms * sign;
        Accumulate(ref cpu, ref cpuSamples, PerfFrame.Valid(f.Update + f.Render), sign);
        Accumulate(ref update, ref updateSamples, f.Update, sign);
        Accumulate(ref render, ref renderSamples, f.Render, sign);
        Accumulate(ref alloc, ref allocSamples, f.Alloc, sign);
        Accumulate(ref swap, ref swapSamples, f.Swap, sign);
        Accumulate(ref wait, ref waitSamples, f.BackgroundWait, sign);
        AccumulateGpu(f.Gpu, sign);
        if (f.Detail != null) CpuDetailSamples += sign;
    }

    public void Add(PerfFrame f)
    {
        if (f.Ms <= 0 || !double.IsFinite(f.Ms)) return;
        f = f.Sanitized();
        sequence++;
        if (f.FrameId == 0) f = f with { FrameId = sequence };
        if (Count == Capacity) Accumulate(frames[next], -1);
        else Count++;
        frames[next] = f;
        Accumulate(f, 1);
        next = (next + 1) % Capacity;
        while (peakCount > 0 && peaks[peakHead].Sequence <= sequence - Capacity)
        {
            peakHead = (peakHead + 1) % Capacity;
            peakCount--;
        }
        while (peakCount > 0 && peaks[(peakHead + peakCount - 1) % Capacity].Ms <= f.Ms) peakCount--;
        peaks[(peakHead + peakCount) % Capacity] = (sequence, f.Ms);
        peakCount++;
        tailDirty = true;
    }

    internal int FindAge(long frameId, long epoch)
    {
        for (int age = 0; age < Count; age++)
        {
            var f = this[age];
            if (f.FrameId == frameId && f.Epoch == epoch) return age;
        }
        return -1;
    }

    internal int WorstAge()
    {
        if (Count == 0) return -1;
        double max = Worst;
        for (int age = 0; age < Count; age++)
            if (this[age].Ms == max) return age;
        return -1;
    }

    // The full multi-scenario report keeps ordinary statistics, but CPU
    // snapshots across completed stress runs have a separate finite budget.
    internal int DropOldestCpuDetails(int count)
    {
        int removed = 0;
        for (int age = Count - 1; age >= 0 && removed < count; age--)
        {
            int i = (next - age - 1 + Capacity) % Capacity;
            if (frames[i].Detail == null) continue;
            frames[i] = frames[i] with { Detail = null, DetailAllocated = null };
            removed++;
            CpuDetailSamples--;
        }
        return removed;
    }

    // Results normally arrive only a few frames later, so scan newest first; an
    // expired or invalid sample cannot replace another row.
    public bool TrySetGpu(long frameId, long epoch, double ms)
    {
        if (PerfFrame.Valid(ms) is not double valid) return false;
        for (int age = 0; age < Count; age++)
        {
            int i = (next - age - 1 + Capacity) % Capacity;
            ref PerfFrame f = ref frames[i];
            if (f.FrameId != frameId || f.Epoch != epoch) continue;
            AccumulateGpu(f.Gpu, -1);
            f = f with { Gpu = valid };
            AccumulateGpu(valid, 1);
            return true;
        }
        return false;
    }

    // Percentiles need a sort. Only sort a changed history when requested by the
    // panel or report; the other statistics are exact on every Add.
    public void Summarize()
    {
        if (!tailDirty || Count == 0) return;
        for (int i = 0; i < Count; i++) sorted[i] = frames[i].Ms;
        Array.Sort(sorted, 0, Count);
        int n = (Count + 99) / 100;
        double tail = 0;
        for (int i = Count - n; i < Count; i++) tail += sorted[i];
        low = 1000 * n / tail;
        p95 = sorted[(int)Math.Ceiling(Count * .95) - 1];
        p99 = sorted[(int)Math.Ceiling(Count * .99) - 1];
        tailDirty = false;
    }

    public void Clear()
    {
        // Release scope snapshots immediately on reset/context change, not only after overwrite.
        Array.Clear(frames);
        Count = next = peakHead = peakCount = GpuSamples = CpuDetailSamples = cpuSamples = updateSamples = renderSamples = allocSamples = swapSamples = waitSamples = 0;
        sequence = 0;
        total = cpu = update = render = alloc = gpu = swap = wait = low = p95 = p99 = 0;
        tailDirty = false;
    }

    public IEnumerable<string> Rows()
    {
        yield return PerfFrame.Header + ",capture_gpu_samples,capture_frames," + PerfFrame.DetailHeader + "," + RenderStats.Header;
        for (int i = Count - 1; i >= 0; i--)
            yield return FormattableString.Invariant($"{this[i].Csv},{GpuSamples},{Count},{this[i].DetailCsv},{RenderStats.Csv(this[i].Geometry)}");
    }

    public IEnumerable<string> CpuRows()
    {
        yield return "frame_id,epoch,scope,category,inclusive_ms,exclusive_ms,calls,main_thread_id,frame_ms,capture_scope,width,height";
        for (int i = Count - 1; i >= 0; i--)
        {
            var f = this[i];
            if (f.Detail is not { } d) continue;
            foreach (var e in d.Entries)
                yield return FormattableString.Invariant($"{f.FrameId},{f.Epoch},{PerfFrame.CsvField(e.Name)},{PerfFrame.CsvField(e.Category)},{e.InclusiveMs:F4},{e.ExclusiveMs:F4},{e.Calls},{d.MainThreadId},{f.Ms:F4},{f.Scope},{f.Width},{f.Height}");
        }
    }

    internal static string Save(string label, IEnumerable<string> rows, DateTime? timestamp = null)
    {
        string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "NightOwl Reports");
        Directory.CreateDirectory(folder);
        string file = Path.Combine(folder, $"{label}-{(timestamp ?? DateTime.Now):yyyyMMdd-HHmmss-fff}.csv");
        File.WriteAllLines(file, rows, new UTF8Encoding(true));
        return file;
    }
}

// Selection uses capture identity plus frame ID/epoch, never an age that drifts
// as new frames arrive. It does not keep an evicted snapshot or an old run alive.
internal sealed class PerfSelection
{
    private long historyId, frameId, epoch;
    public bool Pinned { get; private set; }
    public bool Expired { get; private set; }

    private void Bind(PerfHistory history)
    {
        if (historyId == history.Identity) return;
        historyId = history.Identity;
        Pinned = Expired = false;
    }

    public int ResolveAge(PerfHistory history)
    {
        Bind(history);
        if (history.Count == 0) return -1;
        if (!Pinned) return 0;
        int age = history.FindAge(frameId, epoch);
        if (age >= 0) return age;
        Pinned = false;
        Expired = true;
        return 0;
    }

    public void Select(PerfHistory history, int age)
    {
        Bind(history);
        if ((uint)age >= (uint)history.Count) return;
        var f = history[age];
        frameId = f.FrameId; epoch = f.Epoch; Pinned = true; Expired = false;
    }

    public void Latest(PerfHistory history)
    {
        Bind(history);
        Pinned = Expired = false;
    }

    public void Reset()
    {
        historyId = frameId = epoch = 0;
        Pinned = Expired = false;
    }

    public void Move(PerfHistory history, int offset)
    {
        int age = ResolveAge(history);
        if (age >= 0) Select(history, Math.Clamp(age + offset, 0, history.Count - 1));
    }

    // Newest bar is at the right. Empty space on the left is not selectable.
    internal static int GraphAge(float distanceFromRight, float step, int count)
    {
        if (step <= 0 || !float.IsFinite(distanceFromRight) || distanceFromRight < 0) return -1;
        int age = (int)(distanceFromRight / step);
        return (uint)age < (uint)count ? age : -1;
    }
}
