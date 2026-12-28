using System.Numerics;

namespace Engine.Graphics;

/// <summary>Shared sphere meshes and projected height thresholds in framebuffer pixels.</summary>
public static class Lod3D
{
    public const float FullPixels = 96f;
    public const float MediumPixels = 32f;
    public const float LowPixels = 12f;
    public const float ImpostorPixels = 3f;

    internal static Mesh3D MediumSphere { get; } = Mesh3D.Sphere(16, 8);
    private static readonly Mesh3D LowSphere = Mesh3D.Sphere(12, 6);
    private static readonly Mesh3D TinySphere = CreateTinySphere();

    /// <summary>Unit XY quad for the camera-facing sphere shader.</summary>
    public static Mesh3D Impostor { get; } = new(
        [new(new(-.5f,-.5f,0), Vector3.UnitZ), new(new(.5f,-.5f,0), Vector3.UnitZ),
         new(new( .5f, .5f,0), Vector3.UnitZ), new(new(-.5f,.5f,0), Vector3.UnitZ)],
        [0,1,2, 0,2,3]);

    internal static Mesh3D Select(MeshRenderer item, float projectedHeightPixels, bool allowImpostor,
        out int level)
    {
        if (projectedHeightPixels < ImpostorPixels && allowImpostor) { level = 4; return Impostor; }
        if (projectedHeightPixels < LowPixels) { level = 3; return TinySphere; }
        if (projectedHeightPixels < MediumPixels) { level = 2; return LowSphere; }
        if (projectedHeightPixels < FullPixels) { level = 1; return MediumSphere; }
        level = 0;
        return item.Mesh;
    }

    // Project the eight corners and six face centers of a cube onto the sphere.
    // This keeps the full diameter on every axis even at 24 triangles.
    private static Mesh3D CreateTinySphere()
    {
        Vector3[] directions = [
            new(-1,-1,-1), new(1,-1,-1), new(1,1,-1), new(-1,1,-1),
            new(-1,-1, 1), new(1,-1, 1), new(1,1, 1), new(-1,1, 1),
            -Vector3.UnitZ, Vector3.UnitZ, -Vector3.UnitX, Vector3.UnitX, -Vector3.UnitY, Vector3.UnitY
        ];
        List<ushort> indices = new(72);
        void Face(ushort center, ushort a, ushort b, ushort c, ushort d) =>
            indices.AddRange([center,a,b, center,b,c, center,c,d, center,d,a]);
        Face(8, 0,3,2,1);
        Face(9, 4,5,6,7);
        Face(10, 0,4,7,3);
        Face(11, 1,2,6,5);
        Face(12, 0,1,5,4);
        Face(13, 3,7,6,2);
        return new(Array.ConvertAll(directions, d =>
        {
            var n = Vector3.Normalize(d);
            return new Mesh3D.Vertex(n * .5f, n);
        }), indices.ToArray());
    }
}
