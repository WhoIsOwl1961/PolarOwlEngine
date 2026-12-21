namespace Engine;

/// <summary>Ограниченный захват фаз загрузки в обычном запуске на основе CpuProfiler.</summary>
internal sealed class RuntimeLoadTrace
{
    internal const string EnvironmentKey = "NIGHTOWL_PROFILE_LOADS";
    private const int MaxSamples = 32;
    private readonly List<Sample> _samples = new();

    private readonly record struct Sample(string Phase, long FrameId, string Label,
        long AllocatedBytes, CpuProfileFrame Profile);

    internal static RuntimeLoadTrace? CreateIfRequested() =>
        Environment.GetEnvironmentVariable(EnvironmentKey) == "1" ? new() : null;

    internal bool CanCapture => _samples.Count < MaxSamples && !CpuProfiler.Enabled;

    internal void Capture(string phase, long frameId, string label, Action load)
    {
        if (!CanCapture)
        {
            load();
            return;
        }

        long allocated = GC.GetAllocatedBytesForCurrentThread();
        CpuProfiler.BeginFrame();
        try
        {
            using var scope = CpuProfiler.Scope(phase == "boot" ? "Host.BootLoad" : "Host.SceneLoad");
            load();
        }
        finally
        {
            long bytes = GC.GetAllocatedBytesForCurrentThread() - allocated;
            if (CpuProfiler.EndFrame() is { } profile)
                _samples.Add(new(phase, frameId, label, bytes, profile));
        }
    }

    // Не пишем в игровые папки и не добавляем вывод в кадр перехода.
    internal void WriteSummary(TextWriter writer)
    {
        if (_samples.Count == 0) return;
        try
        {
            writer.WriteLine("[NightOwl.Loads] CPU-замеры операций загрузки; не полная длительность кадра.");
            writer.WriteLine("phase,frame,label,load_ms,managed_bytes,scope,inclusive_ms,exclusive_ms,calls");
            foreach (var sample in _samples)
                foreach (var entry in sample.Profile.Entries)
                    writer.WriteLine(FormattableString.Invariant(
                        $"{Csv(sample.Phase)},{sample.FrameId},{Csv(sample.Label)},{sample.Profile.WallMs:F4},{sample.AllocatedBytes},{Csv(entry.Name)},{entry.InclusiveMs:F4},{entry.ExclusiveMs:F4},{entry.Calls}"));
        }
        catch (Exception)
        {
            // Диагностический вывод не влияет на завершение игры, даже если поток вывода уже закрыт.
        }
    }

    private static string Csv(string value) => "\"" + value.Replace("\"", "\"\"") + "\"";
}
