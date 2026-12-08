using Brutal;
using Brutal.GlfwApi;
using Brutal.Numerics;
using Brutal.OpenGlApi;

namespace Engine;

/// <summary>
/// Связка с платформой: окно GLFW, контекст OpenGL 4.1 и игровой цикл.
/// Вместе с папкой Graphics это единственное место, которое знает про BRUTAL.
/// Вызовы повторяют официальные примеры BRUTAL (samples/Demo/DemoBox2D.cs, DemoTexturedQuad.cs).
/// </summary>
internal static class GameHost
{
    public static void Run(Game game)
    {
        var config = game.Config;

        if (!Glfw.Init())
        {
            Glfw.GetError(out var error);
            throw new System.InvalidOperationException($"Не удалось инициализировать GLFW: {error}");
        }

        try
        {
            // OpenGL 4.1 core, как в примерах BRUTAL.
            Glfw.WindowHint(GlfwWindowHint.ContextVersionMajor, 4);
            Glfw.WindowHint(GlfwWindowHint.ContextVersionMinor, 1);
            Glfw.WindowHint(GlfwWindowHint.OpenGlProfile, Glfw.Constants.GLFW_OPENGL_CORE_PROFILE);
            // Этап 1: окно фиксированного размера. Ресайз и виртуальное разрешение будут на этапе 2.
            Glfw.WindowHint(GlfwWindowHint.Resizable, Glfw.Constants.GLFW_FALSE);

            var window = Glfw.CreateWindow(new GlfwWindow.CreateInfo
            {
                Title = config.Title,
                Size = new int2(config.Width, config.Height),
            });
            window.MakeContextCurrent();
            Glfw.SwapInterval(config.VSync ? 1 : 0);
            unsafe
            {
                Glad.Initialize(Glfw.PInvoke.GetProcAddress);
            }

            // Параметры колбэка как у GLFW: окно, клавиша, scancode, действие, модификаторы.
            window.OnKey += (_, key, _, action, _) => game.Keyboard.OnRawKeyEvent(key, action);

            Graphics.GlNative.EnableAlphaBlending();

            using var sprites = new Graphics.SpriteBatch(config.Width, config.Height);
            game.Sprites = sprites;
            game.Load();

            var time = game.Time;
            double step = config.FixedStep;
            double previous = Glfw.Time;
            double accumulator = 0;
            double fpsTimer = 0;
            int fpsFrames = 0;

            while (!window.ShouldClose && !game.QuitRequested)
            {
                double now = Glfw.Time;
                double frameTime = now - previous;
                previous = now;
                if (frameTime > config.MaxFrameTime)
                    frameTime = config.MaxFrameTime;
                accumulator += frameTime;

                Glfw.PollEvents();

                while (accumulator >= step)
                {
                    game.FixedUpdate((float)step);
                    accumulator -= step;
                }

                time.DeltaTime = (float)frameTime;
                time.TotalTime += frameTime;
                time.Alpha = (float)(accumulator / step);
                game.Update(time.DeltaTime);

                var clear = game.ClearColor;
                OpenGl.ClearColor(float4.Rgb(clear.R, clear.G, clear.B));
                OpenGl.Clear(GlClearBit.Color);
                sprites.ResetStats();
                game.Draw();
                window.SwapBuffers();

                game.Keyboard.EndFrame();
                time.FrameCount++;

                fpsFrames++;
                fpsTimer += frameTime;
                if (fpsTimer >= 1.0)
                {
                    time.Fps = (float)(fpsFrames / fpsTimer);
                    fpsFrames = 0;
                    fpsTimer = 0;
                }
            }

            game.Unload();
        }
        finally
        {
            Glfw.Terminate();
        }
    }
}
