using System.Numerics;
using Brutal.OpenGlApi;
using static Brutal.OpenGlApi.OpenGl.Native;

namespace Engine.Graphics;

/* Opaque mesh pass. Create and dispose on the render thread with a current GL context. */
public sealed unsafe class Renderer3D : IDisposable
{
    private readonly GlShader vs, fs;
    private readonly GlProgram program;
    private readonly int vp, light, rightAxis, upAxis, impostor;
    private readonly GlBuffer instances = OpenGl.GenBuffer();
    private readonly record struct Instance(Matrix4x4 World, Vector4 Tint);
    private readonly record struct Batch(Buffers Buffers, int First, int Count);
    private Instance[] data = [];
    private Mesh3D?[] meshes = [];
    private long sourceTriangles;
    private readonly List<Batch> batches = [];
    private Scene3D? staticScene;
    private Matrix4x4 staticCamera;
    private int staticHeight, staticCount;
    public int Culled { get; private set; }
    public int Reduced { get; private set; }
    /// <summary>Triangles in visible meshes before detail reduction.</summary>
    public long SourceTriangles => sourceTriangles;
    public long LastTriangles { get; private set; }
    /// <summary>Visible instances per level in the last draw, from original mesh (0) to impostor (4).</summary>
    public int[] LodCounts { get; } = new int[5];
    /// <summary>Instance data uploaded by the last draw, excluding mesh vertices and indices.</summary>
    public long LastUploadBytes { get; private set; }
    public bool StaticCacheHit { get; private set; }
    public bool ParallelPreparation { get; set; } = true;
    public Vector3 LightDirection { get; set; } = new(-.45f,.85f,.6f);
    [ThreadStatic] internal static long SubmittedTriangles;
    [ThreadStatic] internal static long SubmittedDraws;
    private readonly Dictionary<Mesh3D, Buffers> cache = new();
    private bool disposed;

    private sealed class Buffers : IDisposable
    {
        public readonly Mesh3D Mesh;
        private readonly GlVertexArray array = OpenGl.GenVertexArray();
        private readonly GlBuffer vertices = OpenGl.GenBuffer(), indices = OpenGl.GenBuffer();
        private int instanceStart = -1;
        public Buffers(Mesh3D mesh)
        {
            Mesh = mesh;
            array.Bind();
            vertices.Bind(GlBindTarget.ArrayBuffer);
            OpenGl.BufferData<Mesh3D.Vertex>(GlBindTarget.ArrayBuffer, mesh.Vertices, GlBufferUsage.StaticDraw);
            for (int i = 0; i < 2; i++)
            {
                OpenGl.VertexAttribute(new GlAttribute((uint)i, 3, OpenGl.GL_FLOAT, GlScaling.Float, 24, 12*i));
                OpenGl.EnableVertexAttribArray((uint)i);
            }
            for (uint i = 0; i < 5; i++)
            {
                OpenGl.EnableVertexAttribArray(i+2);
                glVertexAttribDivisor(i+2, 1);
            }
            indices.Bind(GlBindTarget.ElementArrayBuffer);
            OpenGl.BufferData<ushort>(GlBindTarget.ElementArrayBuffer, mesh.Indices, GlBufferUsage.StaticDraw);
        }

        public void Bind(GlBuffer instanceBuffer, int first)
        {
            array.Bind();
            // GL 4.1 has no core baseInstance. Save the batch offset in the mesh VAO.
            if (instanceStart == first) return;
            int offset = checked(first * sizeof(Instance));
            instanceBuffer.Bind(GlBindTarget.ArrayBuffer);
            for (uint i = 0; i < 5; i++)
                OpenGl.VertexAttribute(new GlAttribute(i+2, 4, OpenGl.GL_FLOAT, GlScaling.Float,
                    sizeof(Instance), offset + (int)i*16));
            instanceStart = first;
        }

        public void Dispose()
        {
            OpenGl.DeleteVertexArrays([array]);
            OpenGl.DeleteBuffers([vertices, indices]);
        }
    }

    public Renderer3D()
    {
        vs = OpenGl.CreateShader(GlShaderType.Vertex).SetSource("""
            #version 410 core
            layout(location=0) in vec3 position;
            layout(location=1) in vec3 normal;
            layout(location=2) in mat4 model;
            layout(location=6) in vec4 color;
            uniform mat4 vp;
            uniform vec3 cameraRight, cameraUp;
            uniform bool sphereImpostor;
            out vec3 tint;
            out vec3 N;
            void main(){
                tint = color.rgb;
                if (sphereImpostor) {
                    N = vec3(position.xy * 2.0, 0.0);
                    vec3 corner = cameraRight * position.x + cameraUp * position.y;
                    gl_Position = vp * vec4(model[3].xyz + corner * length(model[0].xyz), 1.0);
                    return;
                }
                mat3 m = mat3(model);
                if (color.w > 0.5) {
                    N = m * normal;
                } else {
                    // Same direction as inverse transpose, even for reflected or sheared models.
                    vec3 a = cross(m[1], m[2]);
                    mat3 cofactor = mat3(a, cross(m[2], m[0]), cross(m[0], m[1]));
                    N = (cofactor * normal) * sign(dot(m[0], a));
                }
                gl_Position = vp * (model * vec4(position,1.0));
            }
            """u8).Compile();
        fs = OpenGl.CreateShader(GlShaderType.Fragment).SetSource("""
            #version 410 core
            in vec3 N;
            in vec3 tint;
            uniform vec3 lightDirection;
            uniform vec3 cameraRight, cameraUp;
            uniform bool sphereImpostor;
            out vec4 pixel;
            void main(){
                vec3 n;
                if (sphereImpostor) {
                    float radius2 = dot(N.xy, N.xy);
                    if (radius2 > 1.0) discard;
                    n = cameraRight * N.x + cameraUp * N.y
                      + cross(cameraRight, cameraUp) * sqrt(1.0 - radius2);
                } else {
                    n = normalize(N);
                }
                float key = max(0.0,dot(n,lightDirection));
                float rim = max(0.0,dot(n,normalize(vec3(0.7,0.4,-0.6))));
                pixel = vec4(tint*(0.32+0.68*key)+vec3(0.12,0.19,0.26)*rim,1.0);
            }
            """u8).Compile();
        program = OpenGl.CreateProgram().Attach(vs, fs).Link();
        vp = Location("vp\0"u8);
        light = Location("lightDirection\0"u8);
        rightAxis = Location("cameraRight\0"u8);
        upAxis = Location("cameraUp\0"u8);
        impostor = Location("sphereImpostor\0"u8);
    }

    private void SetCamera(Matrix4x4 camera, Camera3D view)
    {
        var direction = LightDirection;
        if (direction.LengthSquared() > 0) direction = Vector3.Normalize(direction);
        glUniform3f(light, direction.X, direction.Y, direction.Z);
        glUniformMatrix4fv(vp, 1, default, (float*)&camera);
        var forward = Vector3.Normalize(view.Target - view.Position);
        var right = Vector3.Normalize(Vector3.Cross(forward, view.Up));
        var up = Vector3.Cross(right, forward);
        glUniform3f(rightAxis, right.X, right.Y, right.Z);
        glUniform3f(upAxis, up.X, up.Y, up.Z);
    }

    private void SetImpostor(bool enabled) => glUniform1i(impostor, enabled ? 1 : 0);

    private int Location(ReadOnlySpan<byte> name)
    {
        fixed (byte* p = name)
            return glGetUniformLocation(program, p);
    }

    public void Draw(Scene3D scene, float aspect) => Draw(scene, aspect, 0);

    /// <summary>Rebuild instances each draw. A zero viewport height uses legacy LOD thresholds.</summary>
    public void Draw(Scene3D scene, float aspect, int viewportHeight) =>
        DrawCore(scene, aspect, viewportHeight, false);

    /// <summary>
    /// Keep the visible batches on the GPU until the scene, camera matrix, viewport height
    /// or object count changes. Call <see cref="InvalidateStatic"/> after editing an object's
    /// transform, color, visibility, mesh or LOD settings, or replacing or reordering objects.
    /// A dynamic draw or mesh release also invalidates the cache. Lighting can change freely.
    /// </summary>
    public void DrawStatic(Scene3D scene, float aspect, int viewportHeight) =>
        DrawCore(scene, aspect, viewportHeight, true);

    /// <summary>Force the next static draw to rebuild its instance data.</summary>
    public void InvalidateStatic()
    {
        staticScene = null;
        batches.Clear();
        StaticCacheHit = false;
    }

    private void DrawCore(Scene3D scene, float aspect, int viewportHeight, bool keepStatic)
    {
        using var profile = CpuProfiler.Scope("Render.3D.Draw");
        ObjectDisposedException.ThrowIf(disposed, this);
        ArgumentOutOfRangeException.ThrowIfNegative(viewportHeight);
        var camera = scene.Camera.ViewProjection(aspect);
        int count = scene.Objects.Count;
        StaticCacheHit = keepStatic && scene == staticScene && camera == staticCamera &&
            viewportHeight == staticHeight && count == staticCount;
        LastUploadBytes = 0;
        LastTriangles = 0;
        OpenGl.Enable(GlCapability.DepthTest);
        try
        {
            OpenGl.Clear(GlClearBit.Depth);
            program.Use();
            SetCamera(camera, scene.Camera);
            if (!StaticCacheHit)
            {
                InvalidateStatic();
                Prepare(scene.Objects, camera, viewportHeight);
            }
            using var submit = CpuProfiler.Scope("Render.3D.Submit");
            if (!StaticCacheHit) Upload(count, keepStatic);
            foreach (var batch in batches)
            {
                var mesh = batch.Buffers.Mesh;
                batch.Buffers.Bind(instances, batch.First);
                SetImpostor(mesh == Lod3D.Impostor);
                OpenGl.DrawIndexed(GlTopology.Triangles, GlIndexType.UShort, mesh.Indices.Length, batch.Count, 0, 0, 0);
                SubmittedDraws++;
                long triangles = (long)mesh.TriangleCount * batch.Count;
                LastTriangles += triangles;
                SubmittedTriangles += triangles;
            }
            if (keepStatic && !StaticCacheHit)
            {
                staticScene = scene;
                staticCamera = camera;
                staticHeight = viewportHeight;
                staticCount = count;
            }
        }
        finally { OpenGl.Disable(GlCapability.DepthTest); }
    }

    private void Upload(int count, bool keepStatic)
    {
        // Pack across culled gaps, preserving the original order even for repeated mesh runs.
        int visible = 0, first = 0;
        Mesh3D? current = null;
        for (int i = 0; i < count; i++)
        {
            var mesh = meshes[i];
            if (mesh == null) continue;
            meshes[i] = null;
            if (mesh != current)
            {
                if (current != null) AddBatch(current, first, visible - first);
                current = mesh;
                first = visible;
            }
            if (visible != i) data[visible] = data[i];
            visible++;
        }
        Culled = count - visible;
        Reduced = visible - LodCounts[0];
        if (current == null) return;
        AddBatch(current, first, visible - first);
        instances.Bind(GlBindTarget.ArrayBuffer);
        OpenGl.BufferData<Instance>(GlBindTarget.ArrayBuffer, data.AsSpan(0, visible),
            keepStatic ? GlBufferUsage.StaticDraw : GlBufferUsage.DynamicDraw);
        LastUploadBytes = (long)visible * sizeof(Instance);
    }

    private void AddBatch(Mesh3D mesh, int first, int count)
    {
        if (!cache.TryGetValue(mesh, out var buffers))
            cache.Add(mesh, buffers = new Buffers(mesh));
        batches.Add(new Batch(buffers, first, count));
    }

    private void Prepare(List<MeshRenderer> objects, Matrix4x4 camera, int viewportHeight)
    {
        // Includes waiting for parallel preparation, not the sum of worker-thread CPU.
        using var profile = CpuProfiler.Scope("Render.3D.Prepare");
        Array.Clear(LodCounts);
        sourceTriangles = 0;
        if (objects.Count > data.Length)
        {
            int size = Math.Max(objects.Count, data.Length * 2);
            data = new Instance[size];
            meshes = new Mesh3D?[size];
        }
        if (objects.Count >= 16384 && ParallelPreparation && Environment.ProcessorCount > 1)
            PrepareParallel(objects, camera, viewportHeight);
        else PrepareRange(objects, camera, viewportHeight, 0, objects.Count);
    }

    // Workers write disjoint ranges and merge counters once per block. GL stays on the context thread.
    private void PrepareParallel(List<MeshRenderer> objects, Matrix4x4 camera, int viewportHeight)
    {
        const int block = 1024;
        Parallel.For(0, (objects.Count+block-1)/block, i =>
            PrepareRange(objects, camera, viewportHeight, i*block, Math.Min(objects.Count, (i+1)*block)));
    }

    private void PrepareRange(List<MeshRenderer> objects, Matrix4x4 camera, int viewportHeight, int first, int end)
    {
        Span<int> levels = stackalloc int[5];
        levels.Clear();
        long triangles = 0;
        for (int i = first; i < end; i++)
        {
            meshes[i] = null;
            var item = objects[i];
            if (!item.Visible) continue;
            var m = item.WorldOverride ?? item.Transform.Matrix;
            var mesh = item.Mesh;
            var clip = m * camera;
            var p = Vector4.Transform(mesh.Center, clip);
            var e = mesh.Extent;
            // SIMD interval bounds in homogeneous clip space, including shear and negative scale.
            var r = Vector4.Abs(new Vector4(clip.M11,clip.M12,clip.M13,clip.M14))*e.X
                  + Vector4.Abs(new Vector4(clip.M21,clip.M22,clip.M23,clip.M24))*e.Y
                  + Vector4.Abs(new Vector4(clip.M31,clip.M32,clip.M33,clip.M34))*e.Z;
            var outside = Vector4.Abs(p)-r;
            float w = p.W+r.W;
            if (outside.X>w || outside.Y>w || outside.Z>w || m.GetDeterminant()==0) continue;
            triangles += mesh.TriangleCount;
            bool uniform = IsConformal(item, m);
            int level = 0;
            float nearW = p.W-r.W;
            if (nearW > 0)
            {
                if (viewportHeight > 0 && item.AdaptiveLod)
                {
                    float height = (r.Y + MathF.Abs(p.Y/p.W)*r.W) / nearW * viewportHeight;
                    mesh = Lod3D.Select(item, height, uniform, out level);
                }
                else if (item.LowDetailMesh is {} low && mesh != low &&
                    r.Y + MathF.Abs(p.Y/p.W)*r.W < item.LodThreshold*nearW)
                {
                    mesh = low;
                    level = 1;
                }
            }
            levels[level]++;
            var c = item.Color;
            data[i] = new(m,new(c.R,c.G,c.B,uniform ? 1 : 0));
            meshes[i] = mesh;
        }
        Interlocked.Add(ref sourceTriangles, triangles);
        for (int i = 0; i < levels.Length; i++)
            if (levels[i] != 0) Interlocked.Add(ref LodCounts[i], levels[i]);
    }

    private static bool IsConformal(MeshRenderer item, in Matrix4x4 m)
    {
        // Local transforms have orthogonal axes. A parent transform can also introduce shear.
        if (!item.WorldOverride.HasValue)
        {
            var scale = Vector3.Abs(item.Transform.Scale);
            return scale.X == scale.Y && scale.X == scale.Z;
        }
        var x = new Vector3(m.M11, m.M12, m.M13);
        var y = new Vector3(m.M21, m.M22, m.M23);
        var z = new Vector3(m.M31, m.M32, m.M33);
        float squared = x.LengthSquared(), tolerance = squared * 1e-5f;
        return MathF.Abs(y.LengthSquared() - squared) <= tolerance &&
            MathF.Abs(z.LengthSquared() - squared) <= tolerance &&
            MathF.Abs(Vector3.Dot(x, y)) <= tolerance &&
            MathF.Abs(Vector3.Dot(x, z)) <= tolerance &&
            MathF.Abs(Vector3.Dot(y, z)) <= tolerance;
    }

    public void Release(Mesh3D mesh)
    {
        InvalidateStatic();
        if (cache.Remove(mesh, out var buffers)) buffers.Dispose();
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        InvalidateStatic();
        foreach (var buffers in cache.Values) buffers.Dispose();
        cache.Clear();
        OpenGl.DeleteBuffers([instances]);
        program.Dispose();
        fs.Dispose();
        vs.Dispose();
    }
}
