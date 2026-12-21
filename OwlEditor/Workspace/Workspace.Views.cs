using System.Numerics;
using Brutal.GlfwApi;
using Brutal.ImGuiApi;
using Brutal.OpenGlApi;
using Engine;
using Engine.Components;
using Engine.Graphics;
using Engine.Physics;
using Engine.Scenes;
using float2 = Brutal.Numerics.float2;
using float4 = Brutal.Numerics.float4;

namespace OwlEditor;

internal sealed partial class Workspace
{
    private const float GridStep = 32f;

    private readonly RenderTarget _sceneTarget = new();
    private readonly RenderTarget _gameTarget = new();
    private readonly Camera2D _sceneCamera = new();

    private int _sceneWidth;
    private int _sceneHeight;
    private int _gameWidth;
    private int _gameHeight;
    private Vector2 _gameImageMin;
    private bool _gameViewHovered;
    private bool _gameViewFocused;
    private bool _focusGameView;
    private bool _focusSceneView;
    private bool _showGrid = true;
    private bool _showColliders = true;
    private bool _snap;

    // Мышь в окне «Сцена».
    private bool _dragging;
    private bool _dragMoved;
    private Vector2 _dragOffset;
    private Vector2 _dragStart;
    private bool _dragScreenSpace;

    // Инструмент «Крутить»: поворот выбранного объекта мышью вокруг его точки опоры.
    private bool _rotateTool;
    private bool _rotating;
    private float _rotateStartAngle;
    private float _rotateStartRotation;
    private const float RotateRingRadius = 70f; // пикселей на экране

    // ---------- Окно «Сцена» ----------

    private void DrawSceneView()
    {
        if (_focusSceneView)
        {
            _focusSceneView = false;
            ImGui.SetWindowFocus("Сцена"u8);
        }
        var padding = new float2(0f, 0f);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, in padding);
        bool open = ImGui.Begin("Сцена"u8);
        ImGui.PopStyleVar(1);
        if (!open)
        {
            _sceneWidth = 0;
            ImGui.End();
            return;
        }

        DrawSceneToolbar();

        var available = ImGui.GetContentRegionAvail();
        _sceneWidth = Math.Max(1, (int)available.X);
        _sceneHeight = Math.Max(1, (int)available.Y);
        var origin = ImGui.GetCursorScreenPos();
        var size = new float2(_sceneWidth, _sceneHeight);

        if (_sceneTarget.IsCreated)
        {
            float2? uv0 = new float2(0f, 1f); // в OpenGL картинка «вверх ногами»
            float2? uv1 = new float2(1f, 0f);
            ImGui.Image(Gui.Texture(_sceneTarget.TextureId), in size, in uv0, in uv1);
        }
        else
        {
            ImGui.Dummy(in size);
        }

        // Невидимая кнопка поверх картинки ловит мышь (и не даёт ImGui таскать окно).
        ImGui.SetCursorScreenPos(in origin);
        ImGui.InvisibleButton("##scene-input"u8, in size,
            ImGuiButtonFlags.MouseButtonLeft | ImGuiButtonFlags.MouseButtonRight | ImGuiButtonFlags.MouseButtonMiddle);
        bool hovered = ImGui.IsItemHovered();
        bool active = ImGui.IsItemActive();
        Vector2 local = Gui.V2(ImGui.GetMousePos()) - Gui.V2(origin);

        if (ImGui.BeginDragDropTarget())
        {
            var payload = ImGui.AcceptDragDropPayload("OWL_ASSET"u8);
            if (!payload.IsNull() && _draggedAsset is { } asset)
            {
                Vector2 world = _sceneCamera.ScreenToWorld(local, _sceneWidth, _sceneHeight);
                Defer(() => DropAssetIntoScene(asset, world));
            }
            ImGui.EndDragDropTarget();
        }

        if (_mode3D) Input3D(hovered, active, local);
        else HandleSceneMouse(hovered, active, local);

        // Подсказка поверх картинки, пока сцены нет.
        if (!_sceneLoaded)
        {
            var center = new float2(origin.X + 20f, origin.Y + 20f);
            ImGui.SetCursorScreenPos(in center);
            Gui.Colored(Gui.AccentText, _scripts.IsBuilding ? "Компиляция скриптов… сцена откроется следом." : "Сцена загружается…");
        }
        ImGui.End();
    }

    private void DrawSceneToolbar()
    {
        var spacing = new float2(6f, 4f);
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, in spacing);
        ImGui.SetCursorPosX(8f);
        ImGui.SetCursorPosY(ImGui.GetCursorPosY() + 4f);
        if (ToolButton("2D", !_mode3D)) _mode3D = false;
        ImGui.SameLine();
        if (ToolButton("3D", _mode3D)) _mode3D = true;
        ImGui.SameLine();
        if (_mode3D)
        {
            Tools3D();
            ImGui.PopStyleVar(1);
            return;
        }
        if (ToolButton("Двигать (W)", !_rotateTool))
            _rotateTool = false;
        Gui.Tooltip("ЛКМ по объекту — выбрать и перетащить.");
        ImGui.SameLine();
        if (ToolButton("Крутить (E)", _rotateTool))
            _rotateTool = true;
        Gui.Tooltip("Тяни мышью вокруг выбранного объекта — он поворачивается в плоскости.\nCtrl или «Привязка» — шаг 15°.");
        ImGui.SameLine();
        ImGui.Checkbox("Сетка"u8, ref _showGrid);
        ImGui.SameLine();
        ImGui.Checkbox("Коллайдеры"u8, ref _showColliders);
        ImGui.SameLine();
        ImGui.Checkbox("Привязка"u8, ref _snap);
        Gui.Tooltip("Двигать по сетке 8 px, крутить шагом 15° (то же — с зажатым Ctrl).");
        ImGui.SameLine();
        if (ImGui.SmallButton($"{_sceneCamera.Zoom * 100f:0}%"))
            _sceneCamera.Zoom = 1f;
        Gui.Tooltip("Масштаб вида. Клик — 100%.");
        ImGui.SameLine();
        if (ImGui.SmallButton("К камере игры"u8) && ActiveScene is { } scene)
        {
            _sceneCamera.Position = scene.Camera.Position;
            _sceneCamera.Zoom = scene.Camera.Zoom;
        }
        ImGui.SameLine();
        if (_rotateTool && Selected is { IsDestroyed: false } turning)
            Gui.Colored(Gui.AccentText, $"Угол: {NormalizeDegrees(turning.Transform.Rotation * 180f / MathF.PI):0.#}°");
        else
            Gui.Colored(Gui.Muted, "ЛКМ — выбрать и тащить · ПКМ/колесо зажато — двигать вид · колесо — масштаб · F — к объекту");
        ImGui.PopStyleVar(1);
    }

    private void HandleSceneMouse(bool hovered, bool active, Vector2 local)
    {
        var io = ImGui.GetIO();
        if (ActiveScene is not { } scene)
            return;
        Vector2 world = _sceneCamera.ScreenToWorld(local, _sceneWidth, _sceneHeight);

        // Вид: ПКМ или колесо зажато — двигать; колесо — масштаб к курсору.
        if (active && (ImGui.IsMouseDown(ImGuiMouseButton.Right) || ImGui.IsMouseDown(ImGuiMouseButton.Middle)))
            _sceneCamera.Position -= Gui.V2(io.MouseDelta) / _sceneCamera.Zoom;
        if (hovered && io.MouseWheel != 0f)
        {
            _sceneCamera.Zoom = Math.Clamp(_sceneCamera.Zoom * MathF.Pow(1.15f, io.MouseWheel), 0.02f, 50f);
            _sceneCamera.Position += world - _sceneCamera.ScreenToWorld(local, _sceneWidth, _sceneHeight);
            world = _sceneCamera.ScreenToWorld(local, _sceneWidth, _sceneHeight);
        }

        Vector2 gameScreen = WorldToGameScreen(scene, world);
        if (_rotateTool && HandleRotateTool(scene, hovered, world, gameScreen))
            return;
        if (hovered && ImGui.IsMouseClicked(ImGuiMouseButton.Left))
        {
            var hit = Pick(scene, world, gameScreen);
            Selected = hit;
            _dragging = hit is not null;
            _dragMoved = false;
            _dragStart = local;
            if (hit is not null)
            {
                _dragScreenSpace = IsScreenSpace(hit);
                _dragOffset = hit.Transform.WorldPosition - (_dragScreenSpace ? gameScreen : world);
            }
        }

        if (!_dragging)
            return;
        if (!ImGui.IsMouseDown(ImGuiMouseButton.Left) || Selected is not { IsDestroyed: false } selected)
        {
            _dragging = false;
            return;
        }
        // Небольшой порог: простой клик не сдвигает объект.
        if (!_dragMoved && Vector2.Distance(local, _dragStart) < 3f)
            return;
        _dragMoved = true;
        Vector2 target = (_dragScreenSpace ? gameScreen : world) + _dragOffset;
        if (_snap || io.KeyCtrl)
            target = new Vector2(MathF.Round(target.X / 8f) * 8f, MathF.Round(target.Y / 8f) * 8f);
        selected.Transform.WorldPosition = target;
    }

    /// <summary>
    /// Инструмент «Крутить»: нажатие у выбранного объекта (на нём или внутри кольца) и движение по кругу
    /// поворачивают его вокруг точки опоры. Клик по другому объекту — выбрать его. true — мышь занята поворотом.
    /// </summary>
    private bool HandleRotateTool(Scene scene, bool hovered, Vector2 world, Vector2 gameScreen)
    {
        if (_rotating)
        {
            if (!ImGui.IsMouseDown(ImGuiMouseButton.Left) || Selected is not { IsDestroyed: false } turning)
            {
                _rotating = false;
                return true;
            }
            bool screenSpace = IsScreenSpace(turning);
            Vector2 pivot = turning.Transform.WorldPosition;
            Vector2 mouse = screenSpace ? gameScreen : world;
            float angle = MathF.Atan2(mouse.Y - pivot.Y, mouse.X - pivot.X);
            float rotation = _rotateStartRotation + WrapAngle(angle - _rotateStartAngle);
            if (_snap || ImGui.GetIO().KeyCtrl)
            {
                float step = MathF.PI / 12f; // 15°
                rotation = MathF.Round(rotation / step) * step;
            }
            turning.Transform.Rotation = rotation;
            return true;
        }

        if (!hovered || !ImGui.IsMouseClicked(ImGuiMouseButton.Left) || Selected is not { IsDestroyed: false } selected)
            return false;

        bool selectedScreenSpace = IsScreenSpace(selected);
        Vector2 center = selected.Transform.WorldPosition;
        Vector2 point = selectedScreenSpace ? gameScreen : world;
        Vector2 centerInView = selectedScreenSpace ? GameScreenToWorld(scene, center) : center;
        float distance = Vector2.Distance(centerInView, world) * _sceneCamera.Zoom; // в пикселях экрана
        bool onSelected = GetBounds(selected, out var corners, out _) && Contains(corners, point);
        var hit = Pick(scene, world, gameScreen);
        if (!onSelected && distance > RotateRingRadius + 12f)
            return false; // клик в стороне — обычный выбор
        if (hit is not null && !ReferenceEquals(hit, selected) && distance > RotateRingRadius + 12f)
            return false;

        _rotating = true;
        _rotateStartAngle = MathF.Atan2(point.Y - center.Y, point.X - center.X);
        _rotateStartRotation = selected.Transform.Rotation;
        return true;
    }

    private static float WrapAngle(float radians)
    {
        while (radians > MathF.PI)
            radians -= MathF.Tau;
        while (radians < -MathF.PI)
            radians += MathF.Tau;
        return radians;
    }

    private static float NormalizeDegrees(float degrees)
    {
        degrees %= 360f;
        return degrees < 0f ? degrees + 360f : degrees;
    }

    /// <summary>Кнопка инструмента: подсвечена, если выбрана.</summary>
    private static bool ToolButton(string label, bool selected)
    {
        if (selected)
        {
            var color = Gui.Accent;
            ImGui.PushStyleColor(ImGuiCol.Button, in color);
        }
        bool pressed = ImGui.SmallButton(label);
        if (selected)
            ImGui.PopStyleColor(1);
        return pressed;
    }

    private void FocusOnSelected()
    {
        if (Selected is not { } selected || ActiveScene is not { } scene)
            return;
        if (selected.GetComponent<Model3D>() is { } model)
        {
            _mode3D = true;
            var forward = Forward3D;
            _eye.Target = model.World.Translation;
            _eye.Position = _eye.Target - forward * Math.Max(3,model.Scale.Length()*1.7f);
            return;
        }
        Vector2 point = selected.Transform.WorldPosition;
        if (IsScreenSpace(selected))
            point = GameScreenToWorld(scene, point);
        _sceneCamera.Position = point;
    }

    // ---------- Окно «Игра» ----------

    private void DrawGameView()
    {
        if (_focusGameView)
        {
            _focusGameView = false;
            ImGui.SetWindowFocus("Игра"u8);
        }
        var padding = new float2(0f, 0f);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, in padding);
        bool open = ImGui.Begin("Игра"u8);
        ImGui.PopStyleVar(1);
        if (!open)
        {
            _gameWidth = 0;
            _gameViewFocused = false;
            _gameViewHovered = false;
            ImGui.End();
            return;
        }

        ImGui.SetCursorPosX(8f);
        ImGui.SetCursorPosY(ImGui.GetCursorPosY() + 4f);
        var config = ActiveGame.Config;
        Gui.Colored(Gui.Muted, $"{config.Width}×{config.Height}");
        ImGui.SameLine();
        if (!IsPlaying)
            Gui.Colored(Gui.Muted, "· так сцену увидит игрок. «Играть» (Ctrl+P) — запустить.");
        else if (_gameViewFocused)
            Gui.Colored(Gui.GoodColor, "· управление у игры");
        else
            Gui.Colored(Gui.WarningColor, "· кликни сюда, чтобы управлять игрой");
        if (IsPlaying && ActiveGame.Time.Fps > 0f)
        {
            ImGui.SameLine();
            Gui.Colored(Gui.Muted, $"· {ActiveGame.Time.Fps:0} FPS");
        }

        if (_profiling)
            ImGui.Text($"CPU {_cpuMs:F2} ms | GPU {TimeText(_history.Gpu)} ms ({_history.GpuSamples}/{_history.Count}) | RAM {_ramBytes/1048576.0:F1} MB | Draw calls {_calls}");
        var available = ImGui.GetContentRegionAvail();
        _gameWidth = Math.Max(1, (int)available.X);
        _gameHeight = Math.Max(1, (int)available.Y);
        var origin = ImGui.GetCursorScreenPos();
        var size = new float2(_gameWidth, _gameHeight);
        if (_gameTarget.IsCreated)
        {
            float2? uv0 = new float2(0f, 1f);
            float2? uv1 = new float2(1f, 0f);
            ImGui.Image(Gui.Texture(_gameTarget.TextureId), in size, in uv0, in uv1);
        }
        else
        {
            ImGui.Dummy(in size);
        }
        ImGui.SetCursorScreenPos(in origin);
        ImGui.InvisibleButton("##game-input"u8, in size,
            ImGuiButtonFlags.MouseButtonLeft | ImGuiButtonFlags.MouseButtonRight | ImGuiButtonFlags.MouseButtonMiddle);
        _gameImageMin = Gui.V2(origin);
        _gameViewHovered = ImGui.IsItemHovered();
        _gameViewFocused = IsPlaying && ImGui.IsWindowFocused();
        ImGui.End();
    }

    // ---------- Ввод для игры ----------

    /// <summary>Клавиша (из события окна). Игре — только когда окно «Игра» в фокусе; отпускание — всегда.</summary>
    public void OnKey(int key, GlfwKeyAction action)
    {
        if (_playGame is not { } game)
            return;
        if (action == GlfwKeyAction.Release)
            game.Keyboard.OnKey(key, pressed: false);
        else if (_gameViewFocused && action == GlfwKeyAction.Press)
            game.Keyboard.OnKey(key, pressed: true);
        else if (_gameViewFocused && action == GlfwKeyAction.Repeat)
            game.Keyboard.OnKeyRepeat(key);
    }

    public void OnChar(uint codepoint)
    {
        if (_playGame is { } game && _gameViewFocused)
            game.Keyboard.OnChar(codepoint);
    }

    public void OnMouseButton(int button, bool pressed)
    {
        if (_playGame is not { } game)
            return;
        if (!pressed)
            game.Mouse.OnButton(button, pressed: false);
        else if (_gameViewHovered)
            game.Mouse.OnButton(button, pressed: true);
    }

    public void OnScroll(float amount)
    {
        if (_playGame is { } game && _gameViewHovered)
            game.Mouse.OnScroll(amount);
    }

    /// <summary>Позиция курсора для игры — в её координатах внутри окна «Игра».</summary>
    private void UpdateGameMouse(Game game)
    {
        if (_gameWidth > 0)
        {
            game.Screen.Update(_gameWidth, _gameHeight);
            Vector2 local = Gui.V2(ImGui.GetMousePos()) - _gameImageMin;
            game.Mouse.SetPosition(game.Screen.WindowToVirtual(local.X, local.Y));
        }
        game.Mouse.BeginFrame(); // колесо за кадр и «над интерфейсом» — заново
        if (!_gameViewHovered && !_gameViewFocused)
            game.Mouse.MarkOverUI(); // курсор над окнами редактора — игра его «не видит»
        if (!_gameViewFocused)
            game.Keyboard.CaptureForUI();
    }

    private void EndGameInput()
    {
        if (_playGame is not { } game)
            return;
        game.Keyboard.EndFrame();
        game.Mouse.EndFrame();
    }

    // ---------- Отрисовка в текстуры ----------

    private readonly GpuTimer _gpu = new();
    private bool _profiling;
    private double _cpuMs;
    private int _calls;
    private long _ramBytes, _nextMemorySample;

    private void RenderViews()
    {
        var sprites = _app.Sprites;
        _cpuMs = 0;
        bool recording = SyncProfileContext(keepPreparedSceneTransition: true) &&
            _profilePrepared && _preparedEpoch == _profileEpoch;
        // Pending queries from a previous epoch are retired without changing the new capture.
        using (CpuProfiler.Scope("Editor.Profiler.GpuPoll")) _gpu.Poll(_history, _profileEpoch);
        try
        {
            if (_sceneWidth > 0)
                RenderSceneView(sprites);
            if (_gameWidth > 0)
            {
                if (!recording && !IsPlaying)
                    RenderGameView(sprites);
                else
                {
                    if (recording && (_ramBytes == 0 || Environment.TickCount64 >= _nextMemorySample))
                    {
                        _ramBytes = Environment.WorkingSet;
                        _nextMemorySample = Environment.TickCount64 + 1000;
                    }
                    long triangles = Renderer3D.SubmittedTriangles, calls = Renderer3D.SubmittedDraws;
                    long frameId = recording ? ++_profileFrameId : 0;
                    if (recording) _gpu.Begin(frameId, _profileEpoch);
                    long bytes = recording ? GC.GetAllocatedBytesForCurrentThread() : 0;
                    long start = System.Diagnostics.Stopwatch.GetTimestamp();
                    bool complete = false;
                    try { RenderGameView(sprites); complete = true; }
                    finally
                    {
                        _cpuMs = System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                        if (recording)
                        {
                            _gpu.End();
                            _calls = sprites.DrawCalls + (int)(Renderer3D.SubmittedDraws - calls);
                            _triangles = Renderer3D.SubmittedTriangles - triangles + sprites.SpritesDrawn * 2L;
                            _sprites = sprites.SpritesDrawn;
                            if (complete) RecordGameFrame(GC.GetAllocatedBytesForCurrentThread() - bytes + _updateAlloc, frameId);
                        }
                    }
                }
            }
        }
        catch (Exception exception)
        {
            if (IsPlaying)
                ReportGameException(exception);
            else
                EditorLog.Error("Ошибка отрисовки: " + exception.Message);
        }
        finally
        {
            RenderTarget.Unbind();
            var config = ActiveGame.Config;
            sprites.SetScreenSize(config.Width, config.Height);
        }
    }

    private static void SetupBlending()
    {
        OpenGl.Enable(GlCapability.Blend);
        // Цвет смешивается как обычно, а прозрачность картинки остаётся 1 — иначе ImGui
        // показал бы полупрозрачные места окна насквозь.
        OpenGl.BlendFuncSeparate(OpenGl.GL_SRC_ALPHA, OpenGl.GL_ONE_MINUS_SRC_ALPHA, OpenGl.GL_ONE, OpenGl.GL_ONE_MINUS_SRC_ALPHA);
        OpenGl.Disable(GlCapability.ScissorTest);
    }

    private void RenderSceneView(SpriteBatch sprites)
    {
        using var sample = CpuProfiler.Scope("Editor.Render.ScenePreview");
        _sceneTarget.Resize(_sceneWidth, _sceneHeight);
        _sceneTarget.Bind();
        SetupBlending();
        OpenGl.ClearColor(Brutal.Numerics.float4.Rgb(0.13f, 0.14f, 0.16f));
        OpenGl.Clear(GlClearBit.Color);

        if (ActiveScene is not { } scene)
            return;
        var game = ActiveGame;
        sprites.SetScreenSize(_sceneWidth, _sceneHeight);
        if (_mode3D)
        {
            scene.Draw3D((float)_sceneWidth/_sceneHeight, _eye, _grid3D ? _lines3D : null);
            Handles3D(sprites);
            return;
        }
        Matrix3x2 view = _sceneCamera.GetViewMatrix(_sceneWidth, _sceneHeight);

        // Фон игры — прямоугольником под видимой областью камеры игры.
        Vector2[] frame = GetGameFrame(scene);
        sprites.Begin(view);
        DrawQuad(sprites, frame, game.ClearColor);
        if (_showGrid)
            DrawGrid(sprites);
        sprites.End();

        Matrix3x2.Invert(scene.Camera.GetViewMatrix(game.ScreenWidth, game.ScreenHeight), out var screenToWorld);
        scene.DrawEditor(sprites, view, screenToWorld * view);

        // Поверх: рамка камеры игры, коллайдеры, выделение.
        sprites.Begin(view);
        float pixel = 1f / _sceneCamera.Zoom;
        DrawOutline(sprites, frame, new Color(1f, 1f, 1f, 0.55f), 1.5f * pixel);
        if (_showColliders)
            DrawColliders(sprites, scene, game);
        if (Selected is { IsDestroyed: false } selected && GetBounds(selected, out var corners, out bool screenSpace))
        {
            if (screenSpace)
            {
                for (int i = 0; i < corners.Length; i++)
                    corners[i] = GameScreenToWorld(scene, corners[i]);
            }
            DrawOutline(sprites, corners, new Color(1f, 0.72f, 0.2f), 2f * pixel);
            // Точка опоры объекта.
            Vector2 pivot = screenSpace ? GameScreenToWorld(scene, selected.Transform.WorldPosition) : selected.Transform.WorldPosition;
            sprites.DrawRect(pivot - new Vector2(3f * pixel), new Vector2(6f * pixel), new Color(1f, 0.72f, 0.2f));
            if (_rotateTool)
                DrawRotateGizmo(sprites, pivot, selected.Transform.WorldRotation, pixel);
        }
        sprites.End();
    }

    private void RenderGameView(SpriteBatch sprites)
    {
        using var sample = CpuProfiler.Scope("Editor.Render.GameView");
        _gameTarget.Resize(_gameWidth, _gameHeight);
        _gameTarget.Bind();
        SetupBlending();
        var game = ActiveGame;
        var screen = game.Screen;
        screen.Update(_gameWidth, _gameHeight);

        var letterbox = game.LetterboxColor;
        OpenGl.ClearColor(Brutal.Numerics.float4.Rgb(letterbox.R, letterbox.G, letterbox.B));
        OpenGl.Clear(GlClearBit.Color);
        OpenGl.Enable(GlCapability.ScissorTest);
        OpenGl.Scissor(screen.ViewportX, screen.ViewportY, screen.ViewportWidth, screen.ViewportHeight);
        OpenGl.Viewport(screen.ViewportX, screen.ViewportY, screen.ViewportWidth, screen.ViewportHeight);
        var clear = game.ClearColor;
        OpenGl.ClearColor(Brutal.Numerics.float4.Rgb(clear.R, clear.G, clear.B));
        OpenGl.Clear(GlClearBit.Color);

        sprites.SetScreenSize(game.ScreenWidth, game.ScreenHeight);
        sprites.ResetStats();
        if (IsPlaying)
        {
            game.Scene?.DrawInternal(sprites);
            using (CpuProfiler.Scope(game, "Draw", "Game")) game.Draw();
            game.DrawOverlayUI(sprites);
        }
        else if (game.Scene is { } scene)
        {
            scene.Draw3D((float)game.ScreenWidth/game.ScreenHeight);
            scene.DrawEditor(sprites, scene.Camera.GetViewMatrix(game.ScreenWidth, game.ScreenHeight), Matrix3x2.Identity);
        }
        OpenGl.Disable(GlCapability.ScissorTest);
    }

    // ---------- Координаты ----------

    /// <summary>Углы того, что видит камера игры (в мире).</summary>
    private Vector2[] GetGameFrame(Scene scene)
    {
        var game = ActiveGame;
        int w = game.ScreenWidth;
        int h = game.ScreenHeight;
        return
        [
            scene.Camera.ScreenToWorld(Vector2.Zero, w, h),
            scene.Camera.ScreenToWorld(new Vector2(w, 0f), w, h),
            scene.Camera.ScreenToWorld(new Vector2(w, h), w, h),
            scene.Camera.ScreenToWorld(new Vector2(0f, h), w, h),
        ];
    }

    private Vector2 GameScreenToWorld(Scene scene, Vector2 point) =>
        scene.Camera.ScreenToWorld(point, ActiveGame.ScreenWidth, ActiveGame.ScreenHeight);

    private Vector2 WorldToGameScreen(Scene scene, Vector2 point) =>
        scene.Camera.WorldToScreen(point, ActiveGame.ScreenWidth, ActiveGame.ScreenHeight);

    // ---------- Рисование помощников ----------

    private void DrawGrid(SpriteBatch sprites)
    {
        RectF bounds = sprites.ViewBounds;
        if (bounds.Width <= 0f || bounds.Height <= 0f)
            return;
        float step = GridStep;
        while (bounds.Width / step > 120f)
            step *= 2f;
        float thickness = 1f / _sceneCamera.Zoom;
        var line = new Color(1f, 1f, 1f, 0.05f);
        var axis = new Color(1f, 1f, 1f, 0.16f);
        float startX = MathF.Floor(bounds.Left / step) * step;
        for (float x = startX; x <= bounds.Right; x += step)
            sprites.DrawRect(new Vector2(x, bounds.Top), new Vector2(thickness, bounds.Height), MathF.Abs(x) < 0.01f ? axis : line);
        float startY = MathF.Floor(bounds.Top / step) * step;
        for (float y = startY; y <= bounds.Bottom; y += step)
            sprites.DrawRect(new Vector2(bounds.Left, y), new Vector2(bounds.Width, thickness), MathF.Abs(y) < 0.01f ? axis : line);
    }

    private static void DrawColliders(SpriteBatch sprites, Scene scene, Game game)
    {
        var circle = game.Content.CircleTexture;
        var color = new Color(0.35f, 1f, 0.45f, 0.22f);
        var trigger = new Color(0.4f, 0.75f, 1f, 0.2f);
        foreach (var gameObject in scene.Objects)
        {
            if (gameObject.IsDestroyed || !gameObject.IsActiveInHierarchy)
                continue;
            foreach (var component in gameObject.Components)
            {
                if (component is not Collider collider || !collider.Enabled)
                    continue;
                var transform = gameObject.Transform;
                collider.DrawDebug(sprites, circle, transform.WorldPosition, transform.WorldRotation, transform.WorldScale,
                    collider.IsTrigger ? trigger : color);
            }
        }
    }

    /// <summary>Кольцо поворота и «стрелка» текущего угла.</summary>
    private void DrawRotateGizmo(SpriteBatch sprites, Vector2 center, float rotation, float pixel)
    {
        float radius = RotateRingRadius * pixel;
        var ring = _rotating ? new Color(0.45f, 0.8f, 1f, 0.95f) : new Color(0.45f, 0.8f, 1f, 0.6f);
        const int segments = 64;
        Vector2 previous = center + new Vector2(radius, 0f);
        for (int i = 1; i <= segments; i++)
        {
            float a = i / (float)segments * MathF.Tau;
            Vector2 next = center + new Vector2(MathF.Cos(a), MathF.Sin(a)) * radius;
            DrawLine(sprites, previous, next, ring, 2f * pixel);
            previous = next;
        }
        Vector2 direction = new(MathF.Cos(rotation), MathF.Sin(rotation));
        Vector2 knob = center + direction * radius;
        DrawLine(sprites, center, knob, ring, 2f * pixel);
        sprites.DrawRect(knob - new Vector2(5f * pixel), new Vector2(10f * pixel), new Color(1f, 0.72f, 0.2f));
    }

    private static void DrawQuad(SpriteBatch sprites, Vector2[] corners, Color color)
    {
        // Повёрнутый прямоугольник: один спрайт от угла 0 вдоль сторон 0→1 и 0→3.
        Vector2 side = corners[1] - corners[0];
        Vector2 down = corners[3] - corners[0];
        float width = side.Length();
        float height = down.Length();
        if (width < 0.001f || height < 0.001f)
            return;
        sprites.Draw(sprites.Pixel, corners[0], null, color, MathF.Atan2(side.Y, side.X), Vector2.Zero, new Vector2(width, height));
    }

    private static void DrawOutline(SpriteBatch sprites, Vector2[] corners, Color color, float width)
    {
        for (int i = 0; i < corners.Length; i++)
            DrawLine(sprites, corners[i], corners[(i + 1) % corners.Length], color, width);
    }

    private static void DrawLine(SpriteBatch sprites, Vector2 a, Vector2 b, Color color, float width)
    {
        Vector2 delta = b - a;
        float length = delta.Length();
        if (length < 0.0001f)
            return;
        sprites.Draw(sprites.Pixel, a, null, color, MathF.Atan2(delta.Y, delta.X), new Vector2(0f, 0.5f), new Vector2(length, width));
    }

    // ---------- Выбор мышью ----------

    /// <summary>Самый верхний объект под курсором: сначала интерфейс (экранные), потом мир.</summary>
    private GameObject? Pick(Scene scene, Vector2 world, Vector2 gameScreen)
    {
        GameObject? best = null;
        int bestLayer = int.MinValue;
        int bestIndex = -1;
        var objects = scene.Objects;
        for (int i = 0; i < objects.Count; i++)
        {
            var gameObject = objects[i];
            if (gameObject.IsDestroyed || !gameObject.IsActiveInHierarchy)
                continue;
            if (!GetBounds(gameObject, out var corners, out bool screenSpace))
                continue;
            if (!Contains(corners, screenSpace ? gameScreen : world))
                continue;
            int layer = GetLayer(gameObject) + (screenSpace ? 1_000_000 : 0);
            if (layer > bestLayer || (layer == bestLayer && i > bestIndex))
            {
                best = gameObject;
                bestLayer = layer;
                bestIndex = i;
            }
        }
        return best;
    }

    private static int GetLayer(GameObject gameObject)
    {
        foreach (var component in gameObject.Components)
        {
            if (component is IRenderable renderable)
                return renderable.Layer;
        }
        return 0;
    }

    private static bool IsScreenSpace(GameObject gameObject)
    {
        foreach (var component in gameObject.Components)
        {
            if (component is IRenderable { ScreenSpace: true })
                return true;
        }
        return false;
    }

    /// <summary>Четыре угла объекта (с поворотом): спрайт, текст, карта, коллайдер или квадратик вокруг точки.</summary>
    private bool GetBounds(GameObject gameObject, out Vector2[] corners, out bool screenSpace)
    {
        var transform = gameObject.Transform;
        Vector2 position = transform.WorldPosition;
        float rotation = transform.WorldRotation;
        Vector2 scale = Vector2.Abs(transform.WorldScale);
        screenSpace = false;
        Vector2 size;
        Vector2 pivot;
        float pixel = 1f / MathF.Max(_sceneCamera.Zoom, 0.0001f);

        if (gameObject.GetComponent<SpriteRenderer>() is { Texture: { } texture } sprite)
        {
            size = (sprite.Source is { } source ? new Vector2(source.Width, source.Height) : new Vector2(texture.Width, texture.Height)) * scale;
            pivot = sprite.Pivot;
            screenSpace = sprite.ScreenSpace;
        }
        else if (gameObject.GetComponent<TextRenderer>() is { } text && !string.IsNullOrEmpty(text.Text))
        {
            var font = text.Font ?? ActiveGame.Content.DefaultFont;
            float textScale = text.FontSize > 0f ? text.FontSize / font.Size : 1f;
            if (text.ScaleWithTransform)
                textScale *= MathF.Max(scale.X, scale.Y);
            size = font.MeasureString(text.Text, textScale);
            pivot = text.Pivot;
            screenSpace = text.ScreenSpace;
            rotation = 0f;
        }
        else if (gameObject.GetComponent<Tilemap>() is { Width: > 0 } map && map.TileSize > 0f)
        {
            size = new Vector2(map.Width * map.TileSize, map.Height * map.TileSize) * scale;
            pivot = Vector2.Zero;
        }
        else if (gameObject.GetComponent<BoxCollider>() is { } box)
        {
            size = (box.Size.X > 0f && box.Size.Y > 0f ? box.Size : new Vector2(32f)) * scale;
            pivot = new Vector2(0.5f);
            position += Rotate(box.Offset * scale, rotation);
        }
        else if (gameObject.GetComponent<CircleCollider>() is { } circle)
        {
            float radius = (circle.Radius > 0f ? circle.Radius : 16f) * MathF.Max(scale.X, scale.Y);
            size = new Vector2(radius * 2f);
            pivot = new Vector2(0.5f);
            position += Rotate(circle.Offset * scale, rotation);
        }
        else
        {
            // Пустой объект — квадратик 14 px на экране, чтобы его можно было схватить.
            size = new Vector2(14f * pixel);
            pivot = new Vector2(0.5f);
            rotation = 0f;
        }

        Vector2 topLeft = -pivot * size;
        corners =
        [
            position + Rotate(topLeft, rotation),
            position + Rotate(topLeft + new Vector2(size.X, 0f), rotation),
            position + Rotate(topLeft + size, rotation),
            position + Rotate(topLeft + new Vector2(0f, size.Y), rotation),
        ];
        return size.X > 0f && size.Y > 0f;
    }

    private static bool Contains(Vector2[] corners, Vector2 point)
    {
        bool? sign = null;
        for (int i = 0; i < 4; i++)
        {
            Vector2 a = corners[i];
            Vector2 b = corners[(i + 1) % 4];
            float cross = (b.X - a.X) * (point.Y - a.Y) - (b.Y - a.Y) * (point.X - a.X);
            if (MathF.Abs(cross) < 1e-4f)
                continue;
            bool positive = cross > 0f;
            if (sign is null)
                sign = positive;
            else if (sign != positive)
                return false;
        }
        return true;
    }

    private static Vector2 Rotate(Vector2 v, float angle)
    {
        if (angle == 0f)
            return v;
        var (sin, cos) = MathF.SinCos(angle);
        return new Vector2(v.X * cos - v.Y * sin, v.X * sin + v.Y * cos);
    }
}
