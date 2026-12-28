using System.Numerics;
using System.Runtime.InteropServices;
using Engine;
using Engine.Graphics;
using Engine.Scenes;
using Engine.Serialization;
using Brutal.OpenGlApi;

namespace OwlEditor;

// Run with OwlEditor --check-3d. Does not open a user's project.
internal static class Check3D
{
    private sealed class TestGame() : Game(new GameConfig { Title = "OwlEditorCheck3D" });
    [DllImport("opengl32.dll")]
    private static extern void glReadPixels(int x,int y,int w,int h,uint format,uint type,out uint data);

    public static void Run(SpriteBatch sprites)
    {
        using var buffer = new RenderTarget();
        var game = new TestGame();
        try
        {
            foreach (var shape in Enum.GetValues<Primitive3D>())
            {
                var scene = new Scene { EditMode = true };
                var camera = scene.CreateGameObject().AddComponent<SceneCamera3D>();
                camera.Position = new(0,2,4);
                camera.Orthographic = shape == Primitive3D.Cylinder;
                var near = scene.CreateGameObject("front").AddComponent<Model3D>();
                near.Shape = shape;
                near.Tint = new(1,0,0);
                near.Scale = new(1.2f,1,1);
                near.Rotation = new(0,20,0);
                var far = scene.CreateGameObject().AddComponent<Model3D>();
                far.Position = -camera.Position*.25f;
                far.Tint = new(0,1,0);
                int size = 160 + (int)shape*20;
                buffer.Resize(size,size);
                buffer.Bind();
                sprites.SetScreenSize(size,size);
                OpenGl.Disable(GlCapability.ScissorTest);
                OpenGl.ClearColor(Brutal.Numerics.float4.Rgb(0,0,0));
                OpenGl.Clear(GlClearBit.Color);
                scene.Draw3D(1);
                Read(size,shape);
                string json = SceneSerializer.ToJson(SceneSerializer.SaveScene(scene));
                scene.UnloadInternal();
                var play = new FileScene(System.Text.Json.Nodes.JsonNode.Parse(json)!.AsObject(), null);
                game.LoadScene(play);
                game.ApplyPendingScene();
                var restored = play.Find("front")?.GetComponent<Model3D>();
                if (restored?.Shape != shape || restored.Scale != near.Scale || restored.Rotation != near.Rotation ||
                    play.FindComponent<SceneCamera3D>()?.Position != camera.Position)
                    throw new Exception($"3D serialization failed for {shape}");
                OpenGl.Clear(GlClearBit.Color);
                play.DrawInternal(sprites);
                Read(size,shape);
                game.UnloadScene();
                Console.WriteLine($"PASS {shape}: editor, save, play, depth");
            }
            CheckBatches(buffer);
            CheckSceneChanges();
        }
        finally { RenderTarget.Unbind(); }
    }

    private static void CheckSceneChanges()
    {
        var scene = new Scene { EditMode = true };
        try
        {
            var camera = scene.CreateGameObject().AddComponent<SceneCamera3D>();
            camera.Orthographic = true;
            camera.Position = new(0,0,10);
            var parent = scene.CreateGameObject().AddComponent<Model3D>();
            parent.Enabled = false;
            var sphere = scene.CreateGameObject().AddComponent<Model3D>();
            sphere.Transform.SetParent(parent.Transform, false);
            sphere.Shape = Primitive3D.Sphere;
            var other = scene.CreateGameObject().AddComponent<Model3D>();
            other.Enabled = false;

            void Expect(bool hit, long triangles)
            {
                scene.Draw3D(1, viewportHeight: 160);
                var frame = scene.FrameRenderer;
                if (frame == null || frame.StaticCacheHit != hit || frame.LastTriangles != triangles ||
                    frame.LastUploadBytes != (hit ? 0 : 80))
                    throw new Exception($"3D scene invalidation: {hit}, {triangles} expected");
            }
            Expect(false, 960);
            Expect(true, 960);
            sphere.Tint = Color.Green;
            Expect(false, 960);
            parent.Position = Vector3.UnitX;
            Expect(false, 960);
            sphere.AdaptiveLod = true;
            Expect(false, 120);
            Expect(true, 120);
            sphere.Enabled = false;
            other.Enabled = true;
            Expect(false, 12);
            Expect(true, 12);
            other.Enabled = false;
            scene.Draw3D(1, viewportHeight: 160);
            if (scene.FrameRenderer != null) throw new Exception("Stale scene statistics");
            other.Enabled = true;
            Expect(false, 12);
            Console.WriteLine("PASS Model3D cache: tint, parent, LOD, replacement and empty scene");
        }
        finally { scene.UnloadInternal(); }
    }

    private static void CheckBatches(RenderTarget buffer)
    {
        const int size = 160;
        buffer.Resize(size,size);
        buffer.Bind();
        using var renderer = new Renderer3D();
        var scene = new Scene3D();
        scene.Camera.Position = new(0,0,10);
        scene.Camera.Orthographic = true;
        scene.Camera.Height = 8;
        var sphere = Mesh3D.Sphere();
        var left = scene.Add(sphere, new(-2,0,0), Vector3.One, new(1,0,0));
        scene.Add(Mesh3D.Cube, new(-2,0,1), Vector3.One, Color.White).Visible = false;
        scene.Add(sphere, new(50,0,0), Vector3.One, Color.White);
        scene.Add(Mesh3D.Cube, default, new(-1,1.2f,1), new(0,1,0));
        scene.Add(sphere, new(2,0,0), Vector3.One, new(0,0,1));

        static void Expect(bool ok, string detail)
        {
            if (!ok) throw new Exception("3D cache: " + detail);
        }
        static void Channel(int x, int channel)
        {
            glReadPixels(x, size/2, 1, 1, 0x1908, 0x1401, out uint pixel);
            Expect(((pixel >> (8*channel)) & 255) > 60, $"pixel at {x}, channel {channel}, RGBA {pixel:X8}");
        }
        void Draw(bool hit)
        {
            OpenGl.Clear(GlClearBit.Color);
            renderer.DrawStatic(scene, 1, size);
            Expect(renderer.StaticCacheHit == hit && (renderer.LastUploadBytes == 0) == hit, "instance upload");
        }

        // Two separate runs of the same mesh must bind different offsets on every draw.
        foreach (bool hit in new[] { false, true })
        {
            Draw(hit);
            Expect(renderer.Culled == 2 && renderer.LodCounts[0] == 3 && renderer.LastTriangles == 1932, "mixed batch counts");
            Channel(40,0);
            Channel(80,1);
            Channel(120,2);
        }
        left.Color = new(0,0,1);
        renderer.InvalidateStatic();
        Draw(false);
        Channel(40,2);
        renderer.Release(sphere);
        Draw(false);
        renderer.Draw(scene, 1, size);
        Draw(false);
        scene.Objects.Clear();
        var tiny = scene.Add(sphere, default, new(.14f), new(1,0,0));
        tiny.AdaptiveLod = true;
        Draw(false);
        Expect(renderer.LodCounts[4] == 1 && renderer.LastTriangles == 2, "2.8px impostor");
        Channel(80,0);
        scene.Camera.Position = new(10,0,0);
        Draw(false);
        Channel(80,0);
        Draw(true);
        renderer.DrawStatic(scene, 1, size * 2);
        Expect(!renderer.StaticCacheHit && renderer.LodCounts[3] == 1 && renderer.LastTriangles == 24, "viewport resize");
        scene.Camera.Position = new(0,0,10);
        foreach (var (diameter, level) in new[] { (1f,4), (5f,3), (18f,2), (60f,1), (100f,0) })
        {
            scene.Camera.Height = size * .14f / diameter;
            Draw(false);
            Expect(renderer.LodCounts[level] == 1, $"projected diameter {diameter}px");
        }
        scene.Camera.Height = 8;
        tiny.Transform.Scale = new(.12f,.1f,.1f);
        renderer.InvalidateStatic();
        Draw(false);
        Expect(renderer.LodCounts[3] == 1, "distorted sphere uses real geometry");
        Console.WriteLine("PASS 3D framebuffer, mixed batches, invalidation, camera rotation, resize and five LOD levels");
    }

    private static void Read(int size, Primitive3D shape)
    {
        glReadPixels(size/2,size/2,1,1,0x1908,0x1401,out uint rgba);
        if ((rgba & 255)<100 || ((rgba>>8)&255)>75)
            throw new Exception($"3D framebuffer failed for {shape}: {rgba:X8}");
    }
}
