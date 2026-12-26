using System.Numerics;
using Engine.Graphics;

namespace Engine.Scenes;

public enum Primitive3D { Cube, Sphere, Plane, Capsule, Cylinder }

/* Local position, Euler angles in degrees and size in world units. */
public sealed class Model3D : Component
{
    public Primitive3D Shape { get; set; }
    public Vector3 Position { get; set; }
    public Vector3 Rotation { get; set; }
    public Vector3 Scale { get; set; } = Vector3.One;
    public Color Tint { get; set; } = new(.22f,.72f,.87f);

    private static readonly Mesh3D SmallBall = Mesh3D.Sphere(16, 8),
        SmallCapsule = Round(true, 16), SmallCylinder = Round(false, 16);
    internal Mesh3D? LowDetail => Shape switch
    {
        Primitive3D.Sphere => SmallBall, Primitive3D.Capsule => SmallCapsule,
        Primitive3D.Cylinder => SmallCylinder, _ => null
    };
    private static readonly Mesh3D Ball = Mesh3D.Sphere();
    private static readonly Mesh3D Capsule = Round(true), Cylinder = Round(false);
    internal Mesh3D Geometry => Shape switch
    {
        Primitive3D.Sphere => Ball, Primitive3D.Plane => Mesh3D.Plane,
        Primitive3D.Capsule => Capsule, Primitive3D.Cylinder => Cylinder, _ => Mesh3D.Cube
    };

    internal Matrix4x4 ParentMatrix
    {
        get
        {
            for (var parent = Transform.Parent; parent != null; parent = parent.Parent)
                if (parent.GameObject.GetComponent<Model3D>() is { } model) return model.World;
            return Matrix4x4.Identity;
        }
    }
    internal Matrix4x4 World
    {
        get
        {
            var world = Matrix4x4.CreateScale(Scale);
            if (Rotation != Vector3.Zero)
            {
                var r = Rotation * (MathF.PI / 180);
                world *= Matrix4x4.CreateFromYawPitchRoll(r.Y, r.X, r.Z);
            }
            world.Translation = Position;
            return Transform.Parent == null ? world : world * ParentMatrix;
        }
    }
    internal readonly MeshRenderer Instance = new(Mesh3D.Cube);

    private static Mesh3D Round(bool capsule, int slices = 32)
    {
        List<Mesh3D.Vertex> vertices = [];
        List<ushort> indices = [];
        void Ring(float y, float radius, float ny, float nr, bool join)
        {
            int start = vertices.Count;
            for (int i = 0; i < slices; i++)
            {
                float t = i*MathF.Tau/slices;
                var radial = new Vector3(MathF.Cos(t),0,MathF.Sin(t));
                vertices.Add(new(radial*radius + Vector3.UnitY*y, radial*nr + Vector3.UnitY*ny));
                if (!join) continue;
                int a = start+i, b = start+(i+1)%slices;
                if (radius > 0) indices.AddRange([(ushort)(a-slices),(ushort)a,(ushort)b]);
                if (vertices[start-slices].Position.X > 0)
                    indices.AddRange([(ushort)(a-slices),(ushort)b,(ushort)(b-slices)]);
            }
        }
        if (capsule)
        {
            for (int j = -8; j <= 8; j++)
            {
                float angle = j*MathF.PI/16, h = MathF.Sin(angle);
                float r = Math.Abs(j)==8 ? 0 : MathF.Cos(angle);
                Ring(.5f*(h+(j<=0 ? -1 : 1)),r*.5f,h,r,j!=-8);
                if (j==0) Ring(.5f,.5f,0,1,true);
            }
        }
        else
        {
            Ring(-.5f,0,-1,0,false);
            Ring(-.5f,.5f,-1,0,true);
            Ring(-.5f,.5f,0,1,false);
            Ring(.5f,.5f,0,1,true);
            Ring(.5f,.5f,1,0,false);
            Ring(.5f,0,1,0,true);
        }
        return new(vertices.ToArray(),indices.ToArray());
    }
}

public sealed class SceneCamera3D : Component
{
    public Vector3 Position { get; set; } = new(5,4,7);
    public Vector3 Target { get; set; }
    public bool Orthographic { get; set; }
    public float Height { get; set; } = 8;
}

public partial class Scene
{
    private readonly List<Model3D> _models = [];
    private readonly List<SceneCamera3D> _cameras = [];
    private Predicate<Component>? _stale3D;
    private Renderer3D? _gpu3D;
    private readonly Scene3D _world3D = new();

    internal void Draw3D(float aspect, Camera3D? view = null, List<MeshRenderer>? grid = null)
    {
        using var profile = CpuProfiler.Scope("Render.3D.Scene");
        if (_models.Count != 0 || _cameras.Count != 0)
        {
            _stale3D ??= c => c.Owner is null || c.Owner.IsDestroyed || c.Owner.Scene != this;
            _models.RemoveAll(_stale3D);
            _cameras.RemoveAll(_stale3D);
        }
        if (_models.Count == 0 && grid == null)
        {
            _world3D.Objects.Clear();
            return;
        }
        var active = _cameras.Find(static c => c.IsActiveAndEnabled);
        var camera = _world3D.Camera;
        camera.Position = view?.Position ?? active?.Position ?? new Vector3(5,4,7);
        camera.Target = view?.Target ?? active?.Target ?? Vector3.Zero;
        camera.Orthographic = view?.Orthographic ?? active?.Orthographic ?? false;
        camera.Height = Math.Max(.01f,view?.Height ?? active?.Height ?? 8);
        var direction = camera.Target-camera.Position;
        if (direction.LengthSquared()<1e-8f) camera.Target = camera.Position-Vector3.UnitZ;
        camera.Up = Vector3.Cross(direction,Vector3.UnitY).LengthSquared()<1e-8f ? Vector3.UnitZ : Vector3.UnitY;
        _world3D.Objects.Clear();
        if (grid != null) _world3D.Objects.AddRange(grid);
        foreach (var m in _models)
        {
            if (!m.IsActiveAndEnabled) continue;
            m.Instance.Mesh = m.Geometry;
            m.Instance.LowDetailMesh = m.LowDetail;
            m.Instance.Color = m.Tint;
            m.Instance.WorldOverride = m.World;
            _world3D.Objects.Add(m.Instance);
        }
        if (_world3D.Objects.Count != 0)
            (_gpu3D ??= new Renderer3D()).Draw(_world3D, aspect);
    }
}
