using Brutal.GlfwApi;
using Brutal.Numerics;
using Brutal.OpenGlApi;

namespace Engine;

/// <summary>
/// Связка с платформой: окно GLFW, контекст OpenGL 4.1, ввод и игровой цикл.
/// Вместе с GameWindow и папкой Graphics это единственное место, которое знает про BRUTAL.
/// Имена API сверены с пакетами Ahwoo.BRUTAL.Glfw 2026.10.4 и Ahwoo.BRUTAL.OpenGl 2026.10.2.
/// </summary>
internal static class GameHost
{
    public static void Run(Game game)
    {
        var config = game.Config;
        var loadTrace = RuntimeLoadTrace.CreateIfRequested();

        if (!Glfw.Init())
        {
            Glfw.GetError(out var error);
            throw new System.InvalidOperationException($"Не удалось инициализировать GLFW: {error}");
        }

        try
        {
            Glfw.WindowHint(GlfwWindowHint.ContextVersionMajor, 4);
            Glfw.WindowHint(GlfwWindowHint.ContextVersionMinor, 1);
            Glfw.WindowHint(GlfwWindowHint.OpenGlProfile, Glfw.Constants.GLFW_OPENGL_CORE_PROFILE);
            Glfw.WindowHint(GlfwWindowHint.Resizable,
                config.Resizable ? Glfw.Constants.GLFW_TRUE : Glfw.Constants.GLFW_FALSE);

            var glfwWindow = Glfw.CreateWindow(new GlfwWindow.CreateInfo
            {
                Title = config.Title,
                Size = new int2(config.Width, config.Height),
            });
            glfwWindow.MakeContextCurrent();
            unsafe
            {
                Glad.Initialize(Glfw.PInvoke.GetProcAddress);
            }

            var window = new GameWindow(glfwWindow);
            window.VSync = config.VSync;
            game.Window = window;
            if (config.Icon is { } icon)
            {
                try
                {
                    window.SetIcon(game.Content.GetPath(icon));
                }
                catch (Exception exception)
                {
                    Console.WriteLine($"[Window] Значок окна не загружен ({icon}): {exception.Message}");
                }
            }
            if (config.Fullscreen)
                window.SetFullscreen(true);

            // Ввод. Коды клавиш и кнопок мыши в BRUTAL совпадают с GLFW, а значит и с нашими Key / MouseButton.
            glfwWindow.OnKey += (_, key, _, action, _) =>
            {
                if (action == GlfwKeyAction.Press)
                    game.Keyboard.OnKey((int)key, pressed: true);
                else if (action == GlfwKeyAction.Release)
                    game.Keyboard.OnKey((int)key, pressed: false);
                else if (action == GlfwKeyAction.Repeat)
                    game.Keyboard.OnKeyRepeat((int)key);
            };
            glfwWindow.OnChar += (_, codepoint) => game.Keyboard.OnChar(codepoint);
            glfwWindow.OnMouseButton += (_, button, action, _) =>
                game.Mouse.OnButton((int)button, action == GlfwButtonAction.Press);
            glfwWindow.OnScroll += (_, offset) => game.Mouse.OnScroll((float)offset.Y);

            // Прозрачность спрайтов.
            OpenGl.Enable(GlCapability.Blend);
            OpenGl.BlendFunc(OpenGl.GL_SRC_ALPHA, OpenGl.GL_ONE_MINUS_SRC_ALPHA);

            var screen = new Graphics.ScreenScaler(config.Width, config.Height, config.IntegerScaling);
            game.Screen = screen;
            game.Mouse.ScreenSize = new System.Numerics.Vector2(config.Width, config.Height);

            using var sprites = new Graphics.SpriteBatch(config.Width, config.Height);
            game.Sprites = sprites;
            try
            {
            game.Audio.Initialize();
            if (config.EnableEditor)
                game.Editor = new Editor.SceneEditor(game);
            if (loadTrace is null) game.Load();
            else loadTrace.Capture("boot", 0, "Game.Load", game.Load);
            // Логотип BRUTAL перед игрой — всегда (лицензия BRUTAL, п. 2.2).
            // ShowSplash выключает только заставку студии.
            game.StartSplash();

            var time = game.Time;
            double previous = Glfw.Time;
            double accumulator = 0;
            using var limiter = new FrameLimiter();

            while (!glfwWindow.ShouldClose && !game.QuitRequested)
            {
                long frameStart = System.Diagnostics.Stopwatch.GetTimestamp();
                double now = Glfw.Time;
                double frameTime = GameTime.ClampSimulationDelta(now - previous, config.MaxFrameTime);
                previous = now;

                Glfw.PollEvents();

                var framebuffer = glfwWindow.FramebufferSize;
                screen.Update(framebuffer.X, framebuffer.Y);
                UpdateMousePosition(game.Mouse, glfwWindow, screen);
                game.Mouse.BeginFrame();

                long updateStart = System.Diagnostics.Stopwatch.GetTimestamp();

                // Смена сцены, запрошенная в прошлом кадре (или в Load).
                if (loadTrace is { CanCapture: true } && game.PendingScene is { } pending)
                {
                    var path = (pending as Engine.Serialization.FileScene)?.AssetPath;
                    var name = !string.IsNullOrEmpty(path) ? Path.GetFileName(path) : pending.GetType().Name;
                    loadTrace.Capture("scene", time.FrameCount + 1, name, game.ApplyPendingScene);
                }
                else game.ApplyPendingScene();

                // Интерфейс — в начале кадра, раньше игры: так игра в этом же кадре знает,
                // что клик пришёлся на кнопку (Mouse.IsOverUI), а клавиши ушли в поле ввода.
                // Верхний слой (Game.UI) получает мышь первым, интерфейс сцены — после него.
                game.UICursorRequest = null;
                // Редактор (F1) — первым: над его окнами мышь и клавиатура не доходят до игры.
                game.Editor?.BeginFrame((float)frameTime);
                game.UpdateOverlayUI((float)frameTime);
                if (!game.SceneFrozen)
                    game.Scene?.UpdateUI((float)frameTime);
                if (game.Editor is not { IsOpen: true })
                    game.Window.SetUICursor(game.UICursorRequest); // с открытым редактором курсором управляет он

                // На паузе сцена замирает (но рисуется), а игра и её интерфейс продолжают работать.
                game.AdvanceSimulation(frameTime, ref accumulator);
                double updateMs = System.Diagnostics.Stopwatch.GetElapsedTime(updateStart).TotalMilliseconds;
                double renderMs = 0;

                bool minimized = framebuffer.X <= 0 || framebuffer.Y <= 0;
                if (minimized)
                {
                    // Окно свёрнуто: рисовать некуда, не грузим процессор впустую.
                    game.Editor?.EndFrame(canRender: false);
                    System.Threading.Thread.Sleep(16);
                }
                else
                {
                    long renderStart = System.Diagnostics.Stopwatch.GetTimestamp();
                    Render(game, sprites, screen);
                    game.Editor?.EndFrame(canRender: true); // окна редактора — поверх всего, на всё окно
                    renderMs = System.Diagnostics.Stopwatch.GetElapsedTime(renderStart).TotalMilliseconds;
                    glfwWindow.SwapBuffers();
                }

                game.Keyboard.EndFrame();
                game.Mouse.EndFrame();
                time.FrameCount++;

                // Ограничение FPS: ждём начала следующего кадра.
                limiter.Wait(game.MaxFps);

                // Реальное время завершённого кадра включает SwapBuffers, ожидание и фризы.
                // frameTime выше ограничен только для безопасной симуляции.
                time.RecordFrameTiming(System.Diagnostics.Stopwatch.GetElapsedTime(frameStart).TotalSeconds, updateMs, renderMs);
            }

            }
            finally
            {
                game.CloseRuntime(); // пока жив контекст OpenGL (текстуры) и звук (буферы)
                loadTrace?.WriteSummary(Console.Error);
            }
        }
        finally
        {
            Glfw.Terminate();
        }
    }

    private static void Render(Game game, Graphics.SpriteBatch sprites, Graphics.ScreenScaler screen)
    {
        // Состояние OpenGL могли поменять окна редактора — выставляем своё каждый кадр.
        OpenGl.Enable(GlCapability.Blend);
        OpenGl.BlendFunc(OpenGl.GL_SRC_ALPHA, OpenGl.GL_ONE_MINUS_SRC_ALPHA);

        // 1. Всё окно — цветом полос.
        OpenGl.Disable(GlCapability.ScissorTest);
        OpenGl.Viewport(0, 0, screen.FramebufferWidth, screen.FramebufferHeight);
        var letterbox = game.LetterboxColor;
        OpenGl.ClearColor(float4.Rgb(letterbox.R, letterbox.G, letterbox.B));
        OpenGl.Clear(GlClearBit.Color);

        // 2. Игровая область — цветом фона; всё, что за её краем, отрезается.
        OpenGl.Enable(GlCapability.ScissorTest);
        OpenGl.Scissor(screen.ViewportX, screen.ViewportY, screen.ViewportWidth, screen.ViewportHeight);
        OpenGl.Viewport(screen.ViewportX, screen.ViewportY, screen.ViewportWidth, screen.ViewportHeight);
        var clear = game.ClearColor;
        OpenGl.ClearColor(float4.Rgb(clear.R, clear.G, clear.B));
        OpenGl.Clear(GlClearBit.Color);

        sprites.ResetStats();
        game.Scene?.DrawInternal(sprites);
        using (CpuProfiler.Scope(game, "Draw", "Game")) game.Draw();
        game.DrawOverlayUI(sprites);
        game.Editor?.DrawOverlay(sprites);

        OpenGl.Disable(GlCapability.ScissorTest);
    }

    private static void UpdateMousePosition(Input.Mouse mouse, GlfwWindow window, Graphics.ScreenScaler screen)
    {
        // Курсор приходит в координатах окна, а рисуем мы в пикселях кадра.
        // На Windows обычно это одно и то же, но учитываем разницу на всякий случай.
        var cursor = window.CursorPos;
        var size = window.Size;
        float toPixelsX = size.X > 0 ? (float)screen.FramebufferWidth / size.X : 1f;
        float toPixelsY = size.Y > 0 ? (float)screen.FramebufferHeight / size.Y : 1f;
        mouse.SetPosition(screen.WindowToVirtual((float)cursor.X * toPixelsX, (float)cursor.Y * toPixelsY));
    }
}
