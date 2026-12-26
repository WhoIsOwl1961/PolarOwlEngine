using System.Numerics;
using System.Runtime.InteropServices;
using Engine;
using Engine.Graphics;
using Engine.Input;

new Gallery(args.Contains("--smoke")).Run();

sealed class Gallery(bool smoke) : Game(new GameConfig
{
    Title = "Polar Owl Engine 3D   |   WASD orbit   Q/E zoom   Tab projection   Space pause   Esc exit",
    Width = 960, Height = 540, MaxFps = 60, SaveFolder = "OneOwlStep/Sandbox3D"
})
{
    private readonly Engine.Scenes.Scene stage = new();
    private readonly Scene3D scene = new();
    private Renderer3D renderer = null!;
    private MeshRenderer crystal = null!, moon = null!;
    private float yaw = .55f, pitch = .42f, distance = 9, time;
    private bool freeze;

    protected override void Load()
    {
        LoadScene(stage);
        ClearColor = new(.035f, .055f, .11f);
        renderer = new();
        var stone = new Color(.21f,.31f,.46f);
        var gold = new Color(1,.63f,.19f);
        var aqua = new Color(.09f,.85f,.81f);
        var sphere = Mesh3D.Sphere();
        for (int x = -4; x <= 4; x++)
        for (int z = -4; z <= 4; z++)
            scene.Add(Mesh3D.Plane, new(x,0,z), new(.97f,1,.97f),
                (x+z)%2 == 0 ? new(.12f,.18f,.31f) : new(.15f,.23f,.36f));
        scene.Add(Mesh3D.Cube, new(0,.15f,0), new(3,.3f,3), stone);
        scene.Add(Mesh3D.Cube, new(0,.34f,0), new(2.6f,.08f,2.6f), gold);
        crystal = scene.Add(Mesh3D.Cube, new(0,1.8f,0), new(1.35f), aqua);
        moon = scene.Add(sphere, default, new(.68f), gold);
        for (int i = 0; i < 8; i++)
        {
            float a = MathF.Tau*i/8;
            var p = new Vector3(MathF.Cos(a),0,MathF.Sin(a))*3.6f;
            float h = i%2 == 0 ? .9f : 1.5f;
            scene.Add(Mesh3D.Cube, p + new Vector3(0,h/2,0), new(.5f,h,.5f), stone);
            scene.Add(sphere, p + new Vector3(0,h+.23f,0), new(.45f), i%2 == 0 ? gold : aqua);
        }
        UpdateCamera();
    }

    private void UpdateCamera()
    {
        var c = scene.Camera;
        c.Target = new(0,1,0);
        c.Position = c.Target + distance * new Vector3(MathF.Sin(yaw)*MathF.Cos(pitch),
            MathF.Sin(pitch),MathF.Cos(yaw)*MathF.Cos(pitch));
        c.Height = distance * .95f;
        crystal.Transform.Rotation = Quaternion.CreateFromYawPitchRoll(time*.65f,.62f,.78f);
        crystal.Transform.Position = new(0,1.8f+.16f*MathF.Sin(time*2),0);
        moon.Transform.Position = new(2.1f*MathF.Cos(time),1.6f+.5f*MathF.Sin(time*2),2.1f*MathF.Sin(time));
    }

    protected override void Update(float dt)
    {
        if (Keyboard.WasPressed(Key.Escape)) Quit();
        if (Keyboard.WasPressed(Key.Tab)) scene.Camera.Orthographic ^= true;
        if (Keyboard.WasPressed(Key.Space)) freeze ^= true;
        if (!freeze) time += dt;
        yaw += Keyboard.Axis(Key.A,Key.D)*dt*1.6f;
        pitch = Math.Clamp(pitch+Keyboard.Axis(Key.S,Key.W)*dt,.08f,1.48f);
        distance = Math.Clamp(distance+Keyboard.Axis(Key.E,Key.Q)*dt*5,4,22);
        UpdateCamera();
    }

    protected override void Draw()
    {
        if (Scene != stage) return;
        renderer.Draw(scene, (float)ScreenWidth/ScreenHeight);
        if (!smoke) return;
        var test = new Scene3D();
        test.Camera.Position = new(0,0,4);
        test.Add(Mesh3D.Cube, Vector3.UnitZ, Vector3.One, new(1,0,0));
        test.Add(Mesh3D.Cube, Vector3.Zero, Vector3.One, new(0,1,0));
        foreach (bool ortho in new[] { false, true })
        {
            test.Camera.Orthographic = ortho;
            renderer.Draw(test, 16f/9);
            glReadPixels(480,270,1,1,0x1908,0x1401,out uint rgba);
            if ((rgba & 255) < 100 || ((rgba >> 8) & 255) > 70)
                throw new Exception($"Depth test failed: {rgba:X8}");
        }
        Console.WriteLine("PASS GPU depth, perspective and orthographic");
        Quit();
    }

    [DllImport("opengl32.dll")]
    private static extern void glReadPixels(int x,int y,int w,int h,uint format,uint type,out uint data);

    protected override void Unload() => renderer.Dispose();
}
