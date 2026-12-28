using System.Numerics;

namespace Engine.Graphics;

/* Right-handed coordinates, +Y up, camera looks along -Z. Angles in radians. */
public sealed class Transform3D
{
    public Vector3 Position { get; set; }
    public Quaternion Rotation { get; set; } = Quaternion.Identity;
    public Vector3 Scale { get; set; } = Vector3.One;
    public Matrix4x4 Matrix
    {
        get
        {
            var matrix = Matrix4x4.CreateScale(Scale);
            if (Rotation != Quaternion.Identity)
                matrix *= Matrix4x4.CreateFromQuaternion(Quaternion.Normalize(Rotation));
            matrix.Translation = Position;
            return matrix;
        }
    }
}

public sealed class Camera3D
{
    public Vector3 Position { get; set; } = new(0, 2, 6);
    public Vector3 Target { get; set; }
    public Vector3 Up { get; set; } = Vector3.UnitY;
    public float Near { get; set; } = .05f;
    public float Far { get; set; } = 500;
    public float VerticalFov { get; set; } = MathF.PI / 3;
    public bool Orthographic { get; set; }
    public float Height { get; set; } = 8;

    public Matrix4x4 ViewProjection(float aspect)
    {
        if (!(aspect > 0 && Near > 0 && Far > Near && Height > 0) ||
            Vector3.Cross(Target - Position, Up).LengthSquared() < 1e-10f)
            throw new InvalidOperationException("Invalid camera orientation or clipping volume.");
        var projection = Orthographic
            ? Matrix4x4.CreateOrthographic(Height * aspect, Height, Near, Far)
            : Matrix4x4.CreatePerspectiveFieldOfView(VerticalFov, aspect, Near, Far);
        // Numerics uses [0,1] depth. OpenGL 4.1 clips at [-1,1].
        var depth = Matrix4x4.Identity;
        depth.M33 = 2;
        depth.M43 = -1;
        return Matrix4x4.CreateLookAt(Position, Target, Up) * projection * depth;
    }
}

public sealed class Scene3D
{
    public Camera3D Camera { get; } = new();
    public List<MeshRenderer> Objects { get; } = new();
    private readonly Stack<MeshRenderer> pool = new();

    /* Returns a transient instance to this scene. Discard external references after success. */
    public bool Recycle(MeshRenderer item)
    {
        if (!Objects.Remove(item)) return false;
        item.Mesh = Mesh3D.Cube;
        item.LowDetailMesh = null;
        item.AdaptiveLod = false;
        item.LodThreshold = .025f;
        item.WorldOverride = null;
        item.Visible = true;
        item.Transform.Rotation = Quaternion.Identity;
        if (pool.Count < 4096) pool.Push(item);
        return true;
    }

    public MeshRenderer Add(Mesh3D mesh, Vector3 position, Vector3 scale, Color color)
    {
        if (!pool.TryPop(out var item)) item = new MeshRenderer(mesh);
        item.Mesh = mesh;
        item.Color = color;
        item.Transform.Position = position;
        item.Transform.Scale = scale;
        Objects.Add(item);
        return item;
    }
}

public sealed class MeshRenderer(Mesh3D mesh)
{
    internal Matrix4x4? WorldOverride;
    public Mesh3D? LowDetailMesh { get; set; }
    /// <summary>For a unit-diameter sphere at the origin, select shared meshes by pixel height.
    /// Takes precedence over <see cref="LowDetailMesh"/>.</summary>
    public bool AdaptiveLod { get; set; }
    // Projected bounding box height as a fraction of the viewport.
    public float LodThreshold { get; set; } = .025f;
    public Mesh3D Mesh { get; set; } = mesh;
    public Color Color { get; set; } = Color.White;
    public Transform3D Transform { get; } = new();
    public bool Visible { get; set; } = true;
}

public sealed class Mesh3D
{
    public readonly record struct Vertex(Vector3 Position, Vector3 Normal);
    internal readonly Vertex[] Vertices;
    internal readonly ushort[] Indices;
    internal readonly Vector3 Center, Extent;
    public int TriangleCount => Indices.Length / 3;

    public Mesh3D(Vertex[] vertices, ushort[] indices)
    {
        if (indices.Length == 0 || indices.Length % 3 != 0 || indices.Any(i => i >= vertices.Length))
            throw new ArgumentException("Expected valid indexed triangles.");
        Vertices = (Vertex[])vertices.Clone();
        Indices = (ushort[])indices.Clone();
        var min = Vertices[0].Position;
        var max = min;
        foreach (var vertex in Vertices)
        {
            min = Vector3.Min(min, vertex.Position);
            max = Vector3.Max(max, vertex.Position);
        }
        Center = (min + max) * .5f;
        Extent = (max - min) * .5f;
    }

    public static Mesh3D Plane { get; } = Faces([Vector3.UnitY], 0);
    public static Mesh3D Cube { get; } = Faces([Vector3.UnitY,-Vector3.UnitY,
        Vector3.UnitX,-Vector3.UnitX,Vector3.UnitZ,-Vector3.UnitZ], .5f);

    private static Mesh3D Faces(Vector3[] normals, float offset)
    {
        List<Vertex> vertices = [];
        List<ushort> indices = [];
        foreach (var n in normals)
        {
            var a = (n.X == 0 ? Vector3.UnitX : Vector3.UnitZ) * .5f;
            var b = Vector3.Cross(n, a);
            var center = n * offset;
            int first = vertices.Count;
            foreach (var p in new[] { -a-b, a-b, a+b, -a+b })
                vertices.Add(new(center + p, n));
            foreach (int i in new[] { 0,1,2,0,2,3 }) indices.Add((ushort)(first+i));
        }
        return new(vertices.ToArray(), indices.ToArray());
    }

    public static Mesh3D Sphere(int segments = 32, int rings = 16)
    {
        if (segments < 3 || rings < 2 || (segments+1L)*(rings+1L) > 65536)
            throw new ArgumentOutOfRangeException(nameof(segments));
        List<Vertex> vertices = [];
        List<ushort> indices = [];
        for (int j = 0; j <= rings; j++)
        {
            float t = MathF.PI*j/rings;
            for (int i = 0; i <= segments; i++)
            {
                float p = MathF.Tau*i/segments;
                var n = new Vector3(MathF.Sin(t)*MathF.Cos(p), MathF.Cos(t), MathF.Sin(t)*MathF.Sin(p));
                vertices.Add(new(n*.5f, n));
                if (i == segments || j == rings) continue;
                int a = j*(segments+1)+i, b = a+segments+1;
                if (j > 0) indices.AddRange([(ushort)a,(ushort)(a+1),(ushort)b]);
                if (j < rings-1) indices.AddRange([(ushort)(a+1),(ushort)(b+1),(ushort)b]);
            }
        }
        return new(vertices.ToArray(), indices.ToArray());
    }
}
