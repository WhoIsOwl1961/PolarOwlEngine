using System.Numerics;
using System.Reflection;
using Engine.Graphics;
using Engine.Scenes;
using Engine.Serialization;

internal static class Lod3DTests
{
    private delegate Mesh3D SelectMesh(MeshRenderer item, float pixels, bool allowImpostor, out int level);

    internal static void Run(Action<bool, string> check)
    {
        var select = typeof(Lod3D).GetMethod("Select", BindingFlags.Static | BindingFlags.NonPublic)!
            .CreateDelegate<SelectMesh>();
        var world = new Scene3D();
        var item = world.Add(Mesh3D.Sphere(), Vector3.Zero, Vector3.One, Color.White);
        check(!item.AdaptiveLod, "adaptive LOD defaults off");
        item.AdaptiveLod = true;
        foreach (var (pixels, expectedLevel, triangles) in new[] {
            (96f, 0, 960), (95.99f, 1, 224), (32f, 1, 224), (31.99f, 2, 120),
            (12f, 2, 120), (11.99f, 3, 24), (3f, 3, 24), (2.99f, 4, 2)
        })
        {
            var mesh = select(item, pixels, true, out int level);
            check(level == expectedLevel && mesh.TriangleCount == triangles &&
                  (mesh == item.Mesh) == (level == 0) && (mesh == Lod3D.Impostor) == (level == 4) &&
                  select(item, pixels, true, out _) == mesh, $"shared sphere LOD {expectedLevel} at {pixels}px");
        }
        var tiny = select(item, 1f, false, out int fallback);
        check(fallback == 3 && tiny.TriangleCount == 24, "no impostor for a distorted sphere");
        check(OutwardFaces(tiny) && OutwardFaces(Lod3D.Impostor), "tiny sphere and impostor winding");
        check(world.Recycle(item) && !world.Add(Mesh3D.Cube, Vector3.Zero, Vector3.One, Color.White).AdaptiveLod,
            "recycling clears adaptive LOD");

        var scene = new Scene();
        var copy = new Scene();
        var model = scene.CreateGameObject("ball").AddComponent<Model3D>();
        check(!model.AdaptiveLod, "legacy models keep their original LOD by default");
        model.Shape = Primitive3D.Sphere;
        model.AdaptiveLod = true;
        SceneSerializer.LoadInto(copy, SceneSerializer.SaveScene(scene));
        check(copy.Find("ball")?.GetComponent<Model3D>() is { AdaptiveLod: true, Shape: Primitive3D.Sphere },
            "scene round trip preserves sphere LOD");
        copy.Physics.Dispose();
        scene.Physics.Dispose();
    }

    private static bool OutwardFaces(Mesh3D mesh)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var vertices = (Mesh3D.Vertex[])typeof(Mesh3D).GetField("Vertices", flags)!.GetValue(mesh)!;
        var indices = (ushort[])typeof(Mesh3D).GetField("Indices", flags)!.GetValue(mesh)!;
        for (int i = 0; i < indices.Length; i += 3)
        {
            var a = vertices[indices[i]];
            var b = vertices[indices[i + 1]];
            var c = vertices[indices[i + 2]];
            var normal = Vector3.Cross(b.Position - a.Position, c.Position - a.Position);
            if (Vector3.Dot(normal, a.Normal) <= 0) return false;
        }
        return true;
    }
}
