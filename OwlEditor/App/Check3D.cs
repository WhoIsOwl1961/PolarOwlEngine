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
        }
        finally { RenderTarget.Unbind(); }
    }

    private static void Read(int size, Primitive3D shape)
    {
        glReadPixels(size/2,size/2,1,1,0x1908,0x1401,out uint rgba);
        if ((rgba & 255)<100 || ((rgba>>8)&255)>75)
            throw new Exception($"3D framebuffer failed for {shape}: {rgba:X8}");
    }
}
