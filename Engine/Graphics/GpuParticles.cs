using System.Numerics;
using Brutal.OpenGlApi;
using static Brutal.OpenGlApi.OpenGl.Native;

namespace Engine.Graphics;

/// <summary>Looping ballistic sprites. Velocities and acceleration are in world units per tick.
/// Create and dispose with a current GL context. Draw via SpriteBatch.DrawParticles.</summary>
public sealed unsafe class GpuParticles : IDisposable
{
    private readonly GlVertexArray array;
    private readonly GlBuffer speeds, indices;
    private readonly GlShader vs, fs;
    private readonly GlProgram program;
    private readonly int basis, origin, motion, clock, initial, final;
    private bool disposed;
    public int Count { get; }
    public Vector2 Position { get; set; }
    public Vector2 Size { get; set; } = new(8);
    public Vector2 Acceleration { get; set; }
    public Color StartColor { get; set; } = Color.White;
    public Color EndColor { get; set; } = new(1,1,1,0);
    public int Lifetime { get; }

    public GpuParticles(ReadOnlySpan<Vector2> velocities, int lifetime = 120)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(lifetime);
        ArgumentOutOfRangeException.ThrowIfZero(velocities.Length);
        Count = velocities.Length;
        Lifetime = lifetime;
        vs = OpenGl.CreateShader(GlShaderType.Vertex).SetSource("""
            #version 410 core
            layout(location=0) in vec2 velocity;
            uniform vec4 axes, centerSize, forces, fromColor, toColor;
            uniform ivec2 timing;
            out vec2 vUv;
            out vec4 vColor;
            void main(){
                float age = float((gl_InstanceID + timing.x) % timing.y);
                float steps = min(age+1.0, float(timing.x));
                vec2 offset = steps * (velocity + forces.xy * (age - (steps-1.0)*0.5));
                vUv = vec2(gl_VertexID == 1 || gl_VertexID == 2, gl_VertexID >= 2);
                vec2 p = centerSize.xy + offset + (vUv-0.5)*centerSize.zw;
                gl_Position = vec4(mat2(axes.xy, axes.zw)*p + forces.zw,0,1);
                vColor = mix(fromColor,toColor,age/float(timing.y));
            }
            """u8).Compile();
        fs = OpenGl.CreateShader(GlShaderType.Fragment).SetSource(Shaders.SpriteFragment).Compile();
        program = OpenGl.CreateProgram().Attach(vs,fs).Link();
        int Location(ReadOnlySpan<byte> name)
        {
            fixed (byte* p = name) return glGetUniformLocation(program,p);
        }
        basis = Location("axes\0"u8);
        origin = Location("centerSize\0"u8);
        motion = Location("forces\0"u8);
        clock = Location("timing\0"u8);
        initial = Location("fromColor\0"u8);
        final = Location("toColor\0"u8);
        array = OpenGl.GenVertexArray();
        array.Bind();
        speeds = OpenGl.GenBuffer();
        speeds.Bind(GlBindTarget.ArrayBuffer);
        OpenGl.BufferData<Vector2>(GlBindTarget.ArrayBuffer, velocities, GlBufferUsage.StaticDraw);
        OpenGl.VertexAttribute(new GlAttribute(0,2,OpenGl.GL_FLOAT,GlScaling.Float,8,0));
        OpenGl.EnableVertexAttribArray(0);
        glVertexAttribDivisor(0,1);
        indices = OpenGl.GenBuffer();
        indices.Bind(GlBindTarget.ElementArrayBuffer);
        OpenGl.BufferData<ushort>(GlBindTarget.ElementArrayBuffer, [0,1,2,0,2,3], GlBufferUsage.StaticDraw);
    }

    internal void Draw(Texture texture, Matrix3x2 m, int tick)
    {
        ObjectDisposedException.ThrowIf(disposed,this);
        ArgumentOutOfRangeException.ThrowIfNegative(tick);
        program.Use();
        array.Bind();
        texture.Bind();
        glUniform4f(basis,m.M11,m.M12,m.M21,m.M22);
        glUniform4f(origin,Position.X,Position.Y,Size.X,Size.Y);
        glUniform4f(motion,Acceleration.X,Acceleration.Y,m.M31,m.M32);
        glUniform2i(clock,tick,Lifetime);
        glUniform4f(initial,StartColor.R,StartColor.G,StartColor.B,StartColor.A);
        glUniform4f(final,EndColor.R,EndColor.G,EndColor.B,EndColor.A);
        OpenGl.DrawIndexed(GlTopology.Triangles,GlIndexType.UShort,6,Count,0,0,0);
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        OpenGl.DeleteVertexArrays([array]);
        OpenGl.DeleteBuffers([speeds,indices]);
        program.Dispose();
        fs.Dispose();
        vs.Dispose();
    }
}
