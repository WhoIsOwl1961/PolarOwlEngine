using Brutal.GlfwApi;
using Brutal.ImGuiApi;
using Brutal.ImGuiApi.Backends;
using Brutal.Numerics;
using Brutal.OpenGlApi;
using Engine;
using Engine.Graphics;

namespace OwlEditor;

/*
 * Приложение редактора: окно, Dear ImGui и два экрана — лаунчер (создать / открыть проект)
 * и рабочее место с открытым проектом (Workspace).
 */
internal sealed class EditorApp : IDisposable
{
    public static string Version { get; } = typeof(EditorApp).Assembly.GetName().Version?.ToString(3) ?? "0.0.0";

    private GlfwWindow _glfw = null!;
    private GlfwBackend? _platform;
    private OpenGlBackend? _renderer;
    private ImGuiContextPtr _context;
    private bool _imguiReady;
    private LauncherScreen _launcher = null!;
    private Workspace? _workspace;
    private string? _pendingOpen;
    private bool _pendingClose;
    private bool _quit;
    private readonly List<string> _droppedFiles = new();

    public EditorSettings Settings { get; } = EditorSettings.Load();

    /* Окно (общее для редактора и игры, запущенной кнопкой «Играть»). */
    public GameWindow Window { get; private set; } = null!;

    /* Рендер спрайтов (общий: окна «Сцена» и «Игра»). */
    public SpriteBatch Sprites { get; private set; } = null!;

    /* Версия .NET SDK или null, если dotnet не найден (проверяется в фоне). */
    public Task<string?> SdkVersion { get; } = DotnetRunner.GetSdkVersionAsync();

    public Workspace? Workspace => _workspace;

    public void Run(string? projectToOpen)
    {
        if (!Glfw.Init())
        {
            Glfw.GetError(out var error);
            throw new InvalidOperationException($"Не удалось инициализировать GLFW: {error}");
        }

        try
        {
            Glfw.WindowHint(GlfwWindowHint.ContextVersionMajor, 4);
            if (projectToOpen is "--compare-lod" or "--check-performance" or "--check-3d")
                Glfw.WindowHint(GlfwWindowHint.Visible, Glfw.Constants.GLFW_FALSE);
            Glfw.WindowHint(GlfwWindowHint.ContextVersionMinor, 1);
            Glfw.WindowHint(GlfwWindowHint.OpenGlProfile, Glfw.Constants.GLFW_OPENGL_CORE_PROFILE);
            Glfw.WindowHint(GlfwWindowHint.Resizable, Glfw.Constants.GLFW_TRUE);
            if (Settings.Maximized)
                Glfw.WindowHint(GlfwWindowHint.Maximized, Glfw.Constants.GLFW_TRUE);

            _glfw = Glfw.CreateWindow(new GlfwWindow.CreateInfo
            {
                Title = "Polar Owl Engine",
                Size = new int2(Math.Max(960, Settings.WindowWidth), Math.Max(600, Settings.WindowHeight)),
            });
            _glfw.MakeContextCurrent();
            unsafe
            {
                Glad.Initialize(Glfw.PInvoke.GetProcAddress);
            }

            Window = new GameWindow(_glfw);
            Window.VSync = true;
            string icon = Path.Combine(AppContext.BaseDirectory, "Resources", "PolarOwl.png");
            if (File.Exists(icon))
            {
                try
                {
                    Window.SetIcon(icon);
                }
                catch (Exception exception)
                {
                    EditorLog.Warning("Значок окна не загружен: " + exception.Message);
                }
            }

            Sprites = new SpriteBatch(1280, 720);
            InitImGui();
            if (projectToOpen is "--benchmark" or "--compare-lod")
            {
                bool compare = projectToOpen == "--compare-lod";
                Window.VSync = false;
                using var buffer = new RenderTarget();
                Console.WriteLine(StressScene.Header);
                for (int r = 0; r < StressScene.Widths.Length; r++)
                for (int i = compare ? StressScene.ClassicMillion : 0; i < StressScene.Labels.Length; i++)
                {
                    if (compare && StressScene.Widths[r] != 1920) continue;
                    using var test = new StressScene(i,r);
                    while (!test.Done)
                    {
                        Glfw.PollEvents();
                        if (_glfw.ShouldClose) return;
                        test.Step(Sprites,buffer,_glfw.SwapBuffers);
                    }
                    Console.WriteLine(test.Result("isolated"));
                }
                return;
            }
            if (projectToOpen == "--check-performance")
            {
                PerformanceCheck.Run(Sprites);
                return;
            }
            if (projectToOpen == "--check-3d")
            {
                Check3D.Run(Sprites);
                return;
            }

            // Ввод для игры в окне «Игра». ImGui получает те же события через свой бэкенд.
            _glfw.OnKey += (_, key, _, action, _) => _workspace?.OnKey((int)key, action);
            _glfw.OnChar += (_, codepoint) => _workspace?.OnChar(codepoint);
            _glfw.OnMouseButton += (_, button, action, _) => _workspace?.OnMouseButton((int)button, action == GlfwButtonAction.Press);
            _glfw.OnScroll += (_, offset) => _workspace?.OnScroll((float)offset.Y);
            // Файлы, брошенные мышью из Проводника, — импорт в проект.
            _glfw.OnDrop += (_, _, paths) => _droppedFiles.AddRange(paths);

            _launcher = new LauncherScreen(this);
            if (projectToOpen is not null)
                OpenProject(projectToOpen);

            Loop();

            _workspace?.Dispose();
            _workspace = null;
            Settings.Maximized = _glfw.IsMaximised;
            if (!_glfw.IsMaximised && !_glfw.IsIconified)
            {
                Settings.WindowWidth = _glfw.Size.X;
                Settings.WindowHeight = _glfw.Size.Y;
            }
            Settings.Save();
            _launcher.Dispose();
        }
        finally
        {
            Shutdown(); // пока жив контекст OpenGL
            EditorLog.FlushToDisk();
            Glfw.Terminate();
        }
    }

    /* Открыть проект (в конце кадра). */
    public void OpenProject(string folder) => _pendingOpen = folder;

    /* Закрыть проект и вернуться в лаунчер (в конце кадра). */
    public void CloseProject() => _pendingClose = true;

    /* Закрыть редактор. */
    public void Quit() => _quit = true;

    /* Заголовок окна. */
    private string? _lastTitle;
    public void SetTitle(string title)
    {
        // GLFW вызывает системное обновление заголовка; неизменный заголовок
        // не нужно повторно отправлять Windows сотни раз в секунду.
        if (string.Equals(title, _lastTitle, StringComparison.Ordinal)) return;
        Window.Title = title;
        _lastTitle = title;
    }

    private void InitImGui()
    {
        _context = ImGui.CreateContext();
        var io = ImGui.GetIO();
        io.ConfigFlags |= ImGuiConfigFlags.DockingEnable;
        io.ConfigWindowsMoveFromTitleBarOnly = true; // таскать окна только за заголовок — иначе мешает работе в сцене

        // Шрифт с кириллицей (лежит рядом: Editor/DejaVuSans.ttf). Размер меняется на лету (ImGui 1.92).
        string fontPath = Path.Combine(AppContext.BaseDirectory, "Editor", "DejaVuSans.ttf");
        if (File.Exists(fontPath))
            io.Fonts.AddFontFromFileTTF(fontPath, 17f);
        else
            io.Fonts.AddFontDefault();

        Gui.ApplyTheme(Settings.Theme);

        _platform = new GlfwBackend(_glfw, GlfwBackend.ClientApi.OpenGL);
        _renderer = new OpenGlBackend();
        _imguiReady = true;
    }

    private void Loop()
    {
        double previous = Glfw.Time;
        while (!_quit)
        {
            long frameStart = System.Diagnostics.Stopwatch.GetTimestamp();
            double swapMs = 0, backgroundWaitMs = 0;
            var frameWorkspace = _workspace;
            bool captureCpu = frameWorkspace?.ShouldCaptureCpuDetail == true && !_glfw.IsIconified;
            long threadBytes = captureCpu ? GC.GetAllocatedBytesForCurrentThread() : 0;
            if (captureCpu) CpuProfiler.BeginFrame();
            try
            {
                float dt;
                using (CpuProfiler.Scope("Editor.Events"))
                {
                    if (_glfw.ShouldClose)
                    {
                        _glfw.ShouldClose = false;
                        if (_workspace is { } open)
                            open.ConfirmDiscard(Quit); // несохранённая сцена — сначала спросим
                        else
                            Quit();
                    }

                    Glfw.PollEvents();
                    double now = Glfw.Time;
                    dt = (float)GameTime.ClampSimulationDelta(now - previous, 0.25);
                    previous = now;
                    if (_droppedFiles.Count > 0)
                    {
                        _workspace?.ImportFiles(_droppedFiles.ToArray());
                        _droppedFiles.Clear();
                    }
                }

                using (CpuProfiler.Scope("Editor.ImGui.NewFrame"))
                {
                    Gui.RefreshSystemTheme(Settings.Theme);
                    _renderer!.NewFrame();
                    _platform!.NewFrame();
                    // Temporary ImGui strings share a per-frame buffer.
                    ImString.SharedStorage.Reset();
                    ImGui.NewFrame();
                }

                bool completed = false;
                try
                {
                    using (CpuProfiler.Scope("Editor.Workspace"))
                    {
                        if (frameWorkspace is { } workspace)
                            workspace.Frame(dt);
                        else
                            _launcher.Draw();
                    }
                    completed = true;
                }
                catch (Exception exception)
                {
                    EditorLog.Error("Ошибка редактора: " + exception.Message);
                    EditorLog.Info(exception.ToString());
                    EditorLog.FlushToDisk();
                }

                using (CpuProfiler.Scope("Editor.WorkspaceSwitch")) ApplyPendingSwitch();

                RenderTarget.Unbind();
                var framebuffer = _glfw.FramebufferSize;
                if (framebuffer.X > 0 && framebuffer.Y > 0)
                {
                    using (CpuProfiler.Scope("Editor.ImGui.Render"))
                    {
                        OpenGl.Disable(GlCapability.ScissorTest);
                        OpenGl.Viewport(0, 0, framebuffer.X, framebuffer.Y);
                        OpenGl.ClearColor(float4.Rgb(0.08f, 0.08f, 0.09f));
                        OpenGl.Clear(GlClearBit.Color);
                        ImGui.Render();
                        _renderer.RenderDrawData(ImGui.GetDrawData());
                    }
                    // Explicit waits are separate measurements, never a CPU scope.
                    long swapStart = System.Diagnostics.Stopwatch.GetTimestamp();
                    _glfw.SwapBuffers();
                    swapMs = System.Diagnostics.Stopwatch.GetElapsedTime(swapStart).TotalMilliseconds;
                }
                else
                {
                    using (CpuProfiler.Scope("Editor.ImGui.EndFrame")) ImGui.EndFrame();
                    long waitStart = System.Diagnostics.Stopwatch.GetTimestamp();
                    Thread.Sleep(16);
                    backgroundWaitMs += System.Diagnostics.Stopwatch.GetElapsedTime(waitStart).TotalMilliseconds;
                }

                if (!_glfw.IsFocused && _workspace is not { IsPlaying: true } && _workspace is not { IsStressTesting: true })
                {
                    long waitStart = System.Diagnostics.Stopwatch.GetTimestamp();
                    Thread.Sleep(30);
                    backgroundWaitMs += System.Diagnostics.Stopwatch.GetElapsedTime(waitStart).TotalMilliseconds;
                }

                bool sameCompleted = completed && frameWorkspace != null && ReferenceEquals(frameWorkspace, _workspace);
                CpuProfileFrame? detail = null;
                long? detailBytes = null;
                if (captureCpu)
                {
                    if (sameCompleted && framebuffer.X > 0 && framebuffer.Y > 0)
                    {
                        detailBytes = GC.GetAllocatedBytesForCurrentThread() - threadBytes;
                        detail = CpuProfiler.EndFrame();
                    }
                    else CpuProfiler.CancelFrame();
                    captureCpu = false;
                }
                if (sameCompleted)
                    frameWorkspace!.CompleteFrameTiming(System.Diagnostics.Stopwatch.GetElapsedTime(frameStart).TotalSeconds,
                        swapMs, backgroundWaitMs, detail, detailBytes);
            }
            finally
            {
                // A failed/superseded editor loop must never leak its scopes into the next frame.
                if (captureCpu) CpuProfiler.CancelFrame();
            }
        }
    }
    private void ApplyPendingSwitch()
    {
        if (_pendingClose)
        {
            _pendingClose = false;
            _workspace?.Dispose();
            _workspace = null;
            SetTitle("Polar Owl Engine");
            _launcher.Refresh();
        }
        if (_pendingOpen is { } folder)
        {
            _pendingOpen = null;
            try
            {
                _workspace?.Dispose();
                _workspace = null;
                _workspace = new Workspace(this, folder);
                Settings.Touch(folder, _workspace.Project.Name);
            }
            catch (Exception exception)
            {
                _workspace?.Dispose();
                _workspace = null;
                EditorLog.Error($"Не удалось открыть проект «{folder}»: {exception.Message}");
                _launcher.ShowError($"Не удалось открыть проект: {exception.Message}");
            }
        }
    }

    public void Dispose() => Shutdown();

    private void Shutdown()
    {
        if (!_imguiReady)
            return;
        _imguiReady = false;
        try
        {
            _renderer?.Dispose();
            _platform?.Dispose();
            ImGui.DestroyContext(_context);
            Sprites?.Dispose();
        }
        catch (Exception exception)
        {
            EditorLog.Warning("Ошибка при закрытии: " + exception.Message);
        }
    }
}
