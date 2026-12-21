using System.Numerics;
using Brutal.OpenGlApi;
using static Brutal.OpenGlApi.OpenGl.Native;

namespace Engine.Graphics;

/// <summary>Opaque mesh pass. Create and dispose on the render thread with a current GL context.</summary>
public sealed unsafe class Renderer3D : IDisposable
{
    private readonly GlShader vs, fs;
    private readonly GlProgram program;
    private readonly int vp, light;
    private readonly GlBuffer instances = OpenGl.GenBuffer();
    private readonly record struct Instance(Matrix4x4 World, Vector4 Tint);
    private Instance[] data = [];
    private Mesh3D?[] meshes = [];
    public int Culled { get; private set; }
    public int Reduced { get; private set; }
    public bool ParallelPreparation { get; set; } = true;
    public Vector3 LightDirection { get; set; } = new(-.45f,.85f,.6f);
    [ThreadStatic] internal static long SubmittedTriangles;
    [ThreadStatic] internal static long SubmittedDraws;
    private readonly Dictionary<Mesh3D, Buffers> cache = new();
    private bool disposed;

    private sealed class Buffers : IDisposable
    {
        public readonly GlVertexArray Array = OpenGl.GenVertexArray();
        private readonly GlBuffer vertices = OpenGl.GenBuffer(), indices = OpenGl.GenBuffer();
        public Buffers(Mesh3D mesh, GlBuffer instanceBuffer)
        {
            Array.Bind();
            vertices.Bind(GlBindTarget.ArrayBuffer);
            OpenGl.BufferData<Mesh3D.Vertex>(GlBindTarget.ArrayBuffer, mesh.Vertices, GlBufferUsage.StaticDraw);
            for (int i = 0; i < 2; i++)
            {
                OpenGl.VertexAttribute(new GlAttribute((uint)i, 3, OpenGl.GL_FLOAT, GlScaling.Float, 24, 12*i));
                OpenGl.EnableVertexAttribArray((uint)i);
            }
            instanceBuffer.Bind(GlBindTarget.ArrayBuffer);
            for (uint i = 0; i < 5; i++)
            {
                OpenGl.VertexAttribute(new GlAttribute(i+2, 4, OpenGl.GL_FLOAT, GlScaling.Float, 80, (int)i*16));
                OpenGl.EnableVertexAttribArray(i+2);
                glVertexAttribDivisor(i+2, 1);
            }
            indices.Bind(GlBindTarget.ElementArrayBuffer);
            OpenGl.BufferData<ushort>(GlBindTarget.ElementArrayBuffer, mesh.Indices, GlBufferUsage.StaticDraw);
        }
        public void Dispose()
        {
            OpenGl.DeleteVertexArrays([Array]);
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
            out vec3 tint;
            out vec3 N;
            void main(){
                tint = color.rgb;
                N = transpose(inverse(mat3(model))) * normal;
                gl_Position = vp * model * vec4(position,1.0);
            }
            """u8).Compile();
        fs = OpenGl.CreateShader(GlShaderType.Fragment).SetSource("""
            #version 410 core
            in vec3 N;
            in vec3 tint;
            uniform vec3 lightDirection;
            out vec4 pixel;
            void main(){
                vec3 n = normalize(N);
                float key = max(0.0,dot(n,normalize(lightDirection)));
                float rim = max(0.0,dot(n,normalize(vec3(0.7,0.4,-0.6))));
                pixel = vec4(tint*(0.32+0.68*key)+vec3(0.12,0.19,0.26)*rim,1.0);
            }
            """u8).Compile();
        program = OpenGl.CreateProgram().Attach(vs, fs).Link();
        vp = Location("vp\0"u8);
        light = Location("lightDirection\0"u8);
    }

    private int Location(ReadOnlySpan<byte> name)
    {
        fixed (byte* p = name)
            return glGetUniformLocation(program, p);
    }

    public void Draw(Scene3D scene, float aspect)
    {
        using var profile = CpuProfiler.Scope("Render.3D.Draw");
        ObjectDisposedException.ThrowIf(disposed, this);
        var camera = scene.Camera.ViewProjection(aspect);
        OpenGl.Enable(GlCapability.DepthTest);
        try
        {
            OpenGl.Clear(GlClearBit.Depth);
            program.Use();
            glUniform3f(light, LightDirection.X, LightDirection.Y, LightDirection.Z);
            glUniformMatrix4fv(vp, 1, default, (float*)&camera);
            Prepare(scene.Objects, camera);
            using var submit = CpuProfiler.Scope("Render.3D.Submit");
            Culled = Reduced = 0;
            int start = 0;
            while (start < scene.Objects.Count)
            {
                var mesh = meshes[start];
                if (mesh == null) { Culled++; start++; continue; }
                int end = start, count = 0;
                // Compact across culled gaps without reordering visible instances.
                while (end < scene.Objects.Count)
                {
                    if (meshes[end] == null) { Culled++; end++; continue; }
                    if (meshes[end] != mesh) break;
                    if (mesh != scene.Objects[end].Mesh) Reduced++;
                    if (start + count != end) data[start + count] = data[end];
                    count++;
                    meshes[end++] = null;
                }
                if (!cache.TryGetValue(mesh, out var buffers))
                    cache.Add(mesh, buffers = new Buffers(mesh, instances));
                buffers.Array.Bind();
                instances.Bind(GlBindTarget.ArrayBuffer);
                OpenGl.BufferData<Instance>(GlBindTarget.ArrayBuffer, data.AsSpan(start,count), GlBufferUsage.DynamicDraw);
                OpenGl.DrawIndexed(GlTopology.Triangles, GlIndexType.UShort, mesh.Indices.Length, count, 0, 0, 0);
                SubmittedDraws++;
                SubmittedTriangles += (long)mesh.TriangleCount * count;
                start = end;
            }
        }
        finally { OpenGl.Disable(GlCapability.DepthTest); }
    }

    private void Prepare(List<MeshRenderer> objects, Matrix4x4 camera)
    {
        // Includes waiting for parallel preparation, not the sum of worker-thread CPU.
        using var profile = CpuProfiler.Scope("Render.3D.Prepare");
        if (objects.Count > data.Length)
        {
            int size = Math.Max(objects.Count, data.Length * 2);
            data = new Instance[size];
            meshes = new Mesh3D?[size];
        }
        if (objects.Count >= 4096 && ParallelPreparation && Environment.ProcessorCount > 1)
            PrepareParallel(objects, camera);
        else PrepareRange(objects, camera, 0, objects.Count);
    }

    // Workers only write disjoint ranges. Keep all GL calls on the context thread.
    private void PrepareParallel(List<MeshRenderer> objects, Matrix4x4 camera)
    {
        const int block = 1024;
        Parallel.For(0, (objects.Count+block-1)/block, i =>
            PrepareRange(objects, camera, i*block, Math.Min(objects.Count, (i+1)*block)));
    }

    private void PrepareRange(List<MeshRenderer> objects, Matrix4x4 camera, int first, int end)
    {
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
            float nearW = p.W-r.W;
            if (item.LowDetailMesh is {} low && nearW>0 &&
                r.Y + MathF.Abs(p.Y/p.W)*r.W < item.LodThreshold*nearW)
                mesh = low;
            var c = item.Color;
            data[i] = new(m,new(c.R,c.G,c.B,1));
            meshes[i] = mesh;
        }
    }

    public void Release(Mesh3D mesh)
    {
        if (cache.Remove(mesh, out var buffers)) buffers.Dispose();
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        foreach (var buffers in cache.Values) buffers.Dispose();
        cache.Clear();
        OpenGl.DeleteBuffers([instances]);
        program.Dispose();
        fs.Dispose();
        vs.Dispose();
    }
}
