using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using Engine;
using Engine.Graphics;
using Engine.Physics;
using Engine.Scenes;
using Brutal.OpenGlApi;
using float4 = Brutal.Numerics.float4;

namespace OwlEditor;

// Independent of the project, including its RNG, physics world, assets and time scale.
internal sealed class StressScene : IDisposable
{
    private const int BaseLodCount = 8_192;
    private static readonly int[] LodCounts = [BaseLodCount, BaseLodCount * 3 / 2, BaseLodCount * 2,
        BaseLodCount * 5, BaseLodCount * 8, BaseLodCount * 10, 1_000_000];
    private static readonly NumberFormatInfo CountFormat = new() { NumberGroupSeparator = " " };
    internal static readonly string[] Labels = ["1 000 спрайтов", "10 000 спрайтов", "50 000 спрайтов", "100 000 спрайтов",
        "2 000 тел Box2D", "20 000 частиц", "3D · 120 кубов", "3D · 120 сфер", "3D · 480 сфер и свет",
        "20 000 частиц GPU", .. LodCounts.Select(n => $"3D · {n.ToString("N0", CountFormat)} LOD"),
        "3D · 1 млн · авто"];
    internal static readonly int AdaptiveMillion = Labels.Length - 1;
    internal static readonly int ClassicMillion = AdaptiveMillion - 1;
    internal static readonly int FirstLod = AdaptiveMillion - LodCounts.Length;
    internal static readonly string[] Choices = Labels.Select((label, i) => i == AdaptiveMillion ?
        "3D · 1 000 000 · адаптивный LOD и кеш" : i < FirstLod ? label :
        $"{label}   ×{LodCounts[i - FirstLod] / (double)BaseLodCount:0.#}").ToArray();
    internal static readonly int[] Widths = [1280,1920,2560,3840];
    internal const int Warmup = 20, Samples = 180;
    private readonly GpuTimer timer = new();
    private readonly Scene physics = new();
    private readonly Scene3D world = new();
    private readonly Vector2[] positions, speeds;
    private readonly List<Rigidbody> bodies = new();
    private Texture? dot;
    private GpuParticles? particles;
    private Renderer3D? renderer;
    private long start, ram, drainStart;
    private int drainPolls;
    private PerfFrame? pendingFrame;
    private const long Epoch = 1;
    private int frame;
    public int Kind { get; }
    public int Width { get; }
    public int Height => Width * 9 / 16;
    internal int ReducedObjects => renderer?.Reduced ?? 0;
    internal int CulledObjects => renderer?.Culled ?? 0;
    public PerfHistory History { get; } = new();
    public bool Warming => frame <= Warmup;
    public bool SamplingDone => History.Count >= Samples ||
        (start != 0 && History.Count >= 2 && Stopwatch.GetElapsedTime(start).TotalSeconds >= 12);
    // A few normal frames may retire late queries after the last sample. Never wait
    // synchronously; the bounded drain leaves missing measurements explicitly null.
    public bool Done => SamplingDone && !pendingFrame.HasValue && (timer.PendingCount == 0 || drainPolls >= 32 ||
        (drainStart != 0 && Stopwatch.GetElapsedTime(drainStart).TotalMilliseconds >= 250));
    public StressScene(int kind, int resolution)
    {
        Kind = kind;
        Width = Widths[resolution];
        bool lod = kind >= FirstLod;
        int count = kind == AdaptiveMillion ? LodCounts[^1] : lod ? LodCounts[kind - FirstLod] :
            kind switch {0=>1000,1=>10000,2=>50000,3=>100000,4=>2000,5=>20000,9=>20000,8=>480,_=>120};
        bool threeD = lod || kind is >= 6 and <= 8;
        positions = threeD ? [] : new Vector2[count];
        speeds = threeD ? [] : new Vector2[count];
        try
        {
            if (lod)
            {
                renderer = new Renderer3D();
                world.Camera.Orthographic = true;
                world.Camera.Position = new(0,0,10);
                // Fit every sphere, including the outer columns, at each load level.
                float aspect = Width / (float)Height;
                int columns = (int)MathF.Ceiling(MathF.Sqrt(count * aspect));
                int rows = (count + columns - 1) / columns;
                world.Camera.Height = MathF.Max(rows, columns / aspect);
                world.Objects.EnsureCapacity(count);
                var ball = Mesh3D.Sphere();
                var low = Mesh3D.Sphere(12,6);
                for (int i=0; i<count; i++)
                {
                    var sphere = world.Add(ball, new(i%columns - (columns-1)*.5f, i/columns - (rows-1)*.5f, 0),
                        new(.65f), Color.Gold);
                    sphere.LowDetailMesh = low;
                    sphere.AdaptiveLod = kind == AdaptiveMillion;
                }
                return;
            }
            if (threeD)
            {
                renderer = new Renderer3D();
                Mesh3D mesh = kind == 6 ? Mesh3D.Cube : Mesh3D.Sphere();
                int columns = kind == 8 ? 30 : 15;
                int rows = count / columns;
                world.Camera.Position = new(0,0,36);
                world.Camera.Orthographic = true;
                world.Camera.Height = rows + 1;
                for (int i=0; i<count; i++)
                    world.Add(mesh, new(i%columns - (columns-1)*.5f, i/columns - (rows-1)*.5f, 0),
                        new(.65f), i%3 == 0 ? Color.Gold : Color.Blue);
                return;
            }
            var random = new Random(73);
            dot = Texture.CreateCircle(16, Color.White);
            if (kind == 4) physics.Physics.Gravity = Vector2.Zero;
            for (int i=0; i<count; i++)
            {
                positions[i] = new(random.NextSingle()*1280,random.NextSingle()*720);
                speeds[i] = new(random.NextSingle()*4-2,random.NextSingle()*4-2);
                if (kind == 4)
                {
                    var item = physics.CreateGameObject();
                    item.Transform.Position = new(16+i%64*19,16+i/64*21);
                    var rb = item.AddComponent<Rigidbody>();
                    item.AddComponent<CircleCollider>().Radius = 6;
                    rb.Velocity = speeds[i] * 85;
                    bodies.Add(rb);
                }
            }
            if (kind == 9)
            {
                for (int i=0; i<count; i++) speeds[i] = new(speeds[i].X*2,speeds[i].Y-7);
                particles = new(speeds)
                {
                    Position = new(640,590), Size = new(7.2f), Acceleration = new(0,.09f),
                    StartColor = new(1,.77f,.08f,.32f), EndColor = new(1,.22f,.08f,0)
                };
            }
        }
        catch { Dispose(); throw; }
    }

    private void Advance()
    {
        if (particles != null || Kind >= FirstLod) return;
        if (renderer != null)
        {
            float t = frame * .025f;
            renderer.LightDirection = new(MathF.Sin(t),.4f,MathF.Cos(t));
            for (int i=0; i<world.Objects.Count; i++)
                world.Objects[i].Transform.Rotation = Quaternion.CreateFromYawPitchRoll(t+i,.6f,t);
            return;
        }
        if (Kind == 4)
        {
            physics.Physics.Step(1f/60);
            for (int i=0; i<bodies.Count; i++)
            {
                var rb = bodies[i];
                var v = rb.Velocity;
                var p = positions[i] = rb.Position;
                if ((p.X<7 && v.X<0) || (p.X>1273 && v.X>0)) v.X = -v.X;
                if ((p.Y<7 && v.Y<0) || (p.Y>713 && v.Y>0)) v.Y = -v.Y;
                rb.Velocity = v;
            }
            return;
        }
        for (int i=0; i<positions.Length; i++)
        {
            if (Kind == 5)
            {
                int age = (i+frame)%120;
                if (age == 0 || frame == 1) positions[i] = new(640,590);
                positions[i] += new Vector2(speeds[i].X*2, speeds[i].Y - 7 + age*.09f);
            }
            else
            {
                Vector2 p = positions[i]+speeds[i];
                if (p.X>1280) p.X-=1280; else if (p.X<0) p.X+=1280;
                if (p.Y>720) p.Y-=720; else if (p.Y<0) p.Y+=720;
                positions[i] = p;
            }
        }
    }

    public void Step(SpriteBatch batch, RenderTarget output, Action? swap = null, bool deferCompletion = false)
    {
        timer.Poll(History, Epoch);
        if (SamplingDone)
        {
            if (drainStart == 0) drainStart = Stopwatch.GetTimestamp();
            drainPolls++;
            if (!Done) swap?.Invoke();
            return;
        }
        if (pendingFrame.HasValue) throw new InvalidOperationException("Previous stress frame not completed");
        long begin = Stopwatch.GetTimestamp();
        output.Resize(Width, Height);
        long now = Stopwatch.GetTimestamp();
        frame++;
        if (frame == Warmup + 1) start = begin;
        long allocated = GC.GetAllocatedBytesForCurrentThread();
        using (CpuProfiler.Scope("Editor.Stress.Update")) Advance();
        double update = Stopwatch.GetElapsedTime(now).TotalMilliseconds;
        batch.ResetStats();
        long calls = Renderer3D.SubmittedDraws, triangles = Renderer3D.SubmittedTriangles;
        int w = batch.ScreenWidth, h = batch.ScreenHeight;
        timer.Begin(frame, Epoch);
        long draw = Stopwatch.GetTimestamp();
        using (CpuProfiler.Scope("Editor.Stress.Render"))
        try
        {
            output.Bind();
            OpenGl.Disable(GlCapability.ScissorTest);
            OpenGl.Enable(GlCapability.Blend);
            OpenGl.BlendFuncSeparate(OpenGl.GL_SRC_ALPHA,OpenGl.GL_ONE_MINUS_SRC_ALPHA,OpenGl.GL_ONE,OpenGl.GL_ONE_MINUS_SRC_ALPHA);
            OpenGl.ClearColor(float4.Rgb(.022f,.036f,.07f));
            OpenGl.Clear(GlClearBit.Color);
            if (renderer != null)
            {
                if (Kind == AdaptiveMillion) renderer.DrawStatic(world, Width/(float)Height, Height);
                else renderer.Draw(world, Width/(float)Height, Height);
            }
            else
            {
                batch.SetScreenSize(1280,720);
                batch.Begin();
                try
                {
                    if (particles != null) batch.DrawParticles(particles,dot!,frame);
                    else for (int i=0; i<positions.Length; i++)
                    {
                        Color c = i%5 == 0 ? Color.Gold : new Color(.15f,.7f,1,.75f);
                        if (Kind == 5)
                        {
                            float life = 1 - ((i+frame)%120)/120f;
                            c = new Color(1,.22f+life*.55f,.08f,life*.32f);
                        }
                        batch.Draw(dot!,positions[i],c,0,new Vector2(8),Kind==4 ? .75f : .45f);
                    }
                }
                finally { batch.End(); }
            }
        }
        finally
        {
            timer.End();
            RenderTarget.Unbind();
            batch.SetScreenSize(w,h);
        }
        double render = Stopwatch.GetElapsedTime(draw).TotalMilliseconds;
        long bytes = GC.GetAllocatedBytesForCurrentThread() - allocated;
        if (frame == Warmup || frame%60 == 0) ram = Environment.WorkingSet;
        if (!Warming)
            pendingFrame = new(0, update, render, null, bytes,
                batch.DrawCalls + Renderer3D.SubmittedDraws - calls, batch.SpritesDrawn,
                batch.SpritesDrawn * 2L + Renderer3D.SubmittedTriangles - triangles,
                renderer != null ? world.Objects.Count : positions.Length, bodies.Count,
                Kind == 4 ? physics.Physics.StepMs : 0, ram, PerfFrame.EstimatedBytes,
                frame, Epoch, Scope: deferCompletion ? "stress-editor-loop" : "stress-isolated",
                Width: Width, Height: Height, Geometry: RenderStats.Capture(renderer));
        if (!deferCompletion)
        {
            long swapStart = Stopwatch.GetTimestamp();
            swap?.Invoke();
            double? swapMs = swap == null ? 0 : Stopwatch.GetElapsedTime(swapStart).TotalMilliseconds;
            CompleteFrame(Stopwatch.GetElapsedTime(begin).TotalMilliseconds, swapMs, 0);
        }
    }

    public void CompleteFrame(double elapsedMs, double? swapMs, double? backgroundWaitMs,
        CpuProfileFrame? detail = null, long? detailAllocated = null)
    {
        if (pendingFrame is { } f)
        {
            History.Add(f with { Ms = elapsedMs, Swap = swapMs, BackgroundWait = backgroundWaitMs,
                Detail = detail, DetailAllocated = detailAllocated });
            pendingFrame = null;
        }
        timer.Poll(History, Epoch);
        if (SamplingDone && drainStart == 0) drainStart = Stopwatch.GetTimestamp();
    }
    public const string Header = "mode,scenario,width,height,frames,fps,low_1pct,mean_ms,worst_ms,cpu_mean_ms,gpu_mean_ms,alloc_mean_bytes,draw_calls,sprites,triangles,bodies,working_set_bytes,texture_target_bytes,gpu_samples,gpu_coverage_pct,swap_mean_ms,background_wait_mean_ms,p95_ms,p99_ms,capture_scope," + RenderStats.Header;
    public string Result(string mode)
    {
        var h = History;
        h.Summarize();
        var f = h[0];
        string low = h.Count >= 100 ? h.Low.ToString("F2", System.Globalization.CultureInfo.InvariantCulture) : "";
        return FormattableString.Invariant($"{mode},{Labels[Kind]},{Width},{Height},{h.Count},{h.Fps:F2},{low},{h.Mean:F3},{h.Worst:F3},{h.Cpu:F3},{h.Gpu:F3},{h.Alloc:F0},{f.Calls},{f.Sprites},{f.Triangles},{f.Bodies},{f.Ram},{f.Graphics},{h.GpuSamples},{100.0*h.GpuSamples/h.Count:F2},{h.Swap:F3},{h.BackgroundWait:F3},{h.P95:F3},{h.P99:F3},{f.Scope},{RenderStats.Csv(f.Geometry)}");
    }

    public void Dispose()
    {
        timer.Dispose();
        particles?.Dispose();
        dot?.Dispose();
        renderer?.Dispose();
        physics.UnloadInternal();
    }
}
