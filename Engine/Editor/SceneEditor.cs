using System.Numerics;
using System.Text.Json.Nodes;
using Brutal.ImGuiApi;
using Brutal.ImGuiApi.Backends;
using Engine.Components;
using Engine.Graphics;
using Engine.Input;
using Engine.Physics;
using Engine.Scenes;
using Engine.Serialization;
using float2 = Brutal.Numerics.float2;
using float4 = Brutal.Numerics.float4;

namespace Engine.Editor;

/// <summary>
/// Редактор сцен на Dear ImGui: F1 — открыть/закрыть (если GameConfig.EnableEditor = true).
/// Пока редактор открыт, сцена стоит: объекты выделяются и таскаются мышью, свойства меняются
/// в инспекторе, сцена сохраняется в JSON. «Играть» запускает сцену прямо в редакторе,
/// «Стоп» возвращает её в состояние до запуска.
/// </summary>
public sealed partial class SceneEditor : IDisposable
{
    private const float GridStep = 32f;

    private readonly Game _game;
    private readonly Queue<Action> _deferred = new();
    private ImGuiContextPtr _context;
    private GlfwBackend? _platform;
    private OpenGlBackend? _renderer;
    private bool _initialized;
    private bool _frameStarted;

    // Состояние «Играть / Стоп».
    private JsonObject? _snapshot;
    private Type? _snapshotSceneType;
    private string? _snapshotPath;

    // Мышь в сцене.
    private bool _dragging;
    private bool _dragMoved;
    private Vector2 _dragOffset;
    private Vector2 _dragStartMouse;

    private string _status = "";
    private float _statusTimer;

    internal SceneEditor(Game game)
    {
        _game = game;
    }

    /// <summary>Редактор открыт.</summary>
    public bool IsOpen { get; private set; }

    /// <summary>Сцена запущена кнопкой «Играть» (идёт, хотя редактор открыт).</summary>
    public bool IsPlaying { get; private set; }

    /// <summary>Выделенный объект.</summary>
    public GameObject? Selected { get; set; }

    /// <summary>Рисовать сетку в сцене.</summary>
    public bool ShowGrid { get; set; } = true;

    /// <summary>Сцена стоит, пока редактор открыт и не нажато «Играть».</summary>
    internal bool PausesScene => IsOpen && !IsPlaying;

    private Scene? Scene => _game.Scene;

    public void Open()
    {
        if (IsOpen)
            return;
        if (!_initialized && !Initialize())
            return;
        IsOpen = true;
        IsPlaying = false;
        SetStatus("Редактор открыт. F1 — закрыть, ЛКМ — выделить и тащить, ПКМ — двигать вид, колесо — зум.");
    }

    public void Close()
    {
        if (!IsOpen)
            return;
        IsOpen = false;
        IsPlaying = false;
        _dragging = false;
        _game.Window.RefreshCursor();
    }

    public void Toggle()
    {
        if (IsOpen)
            Close();
        else
            Open();
    }

    private bool Initialize()
    {
        try
        {
            _context = ImGui.CreateContext();
            var io = ImGui.GetIO();
            io.ConfigFlags |= ImGuiConfigFlags.DockingEnable;

            // Шрифт с кириллицей лежит рядом с игрой (Editor/DejaVuSans.ttf). Буквы догружаются сами по мере надобности.
            string fontPath = Path.Combine(AppContext.BaseDirectory, "Editor", "DejaVuSans.ttf");
            if (File.Exists(fontPath))
                io.Fonts.AddFontFromFileTTF(fontPath, 17f);
            else
                io.Fonts.AddFontDefault();

            ImGui.StyleColorsDark(ImGui.GetStyle());
            var style = ImGui.GetStyle();
            style.WindowRounding = 6f;
            style.FrameRounding = 4f;
            style.GrabRounding = 4f;

            _platform = new GlfwBackend(_game.Window.Native, GlfwBackend.ClientApi.OpenGL);
            _renderer = new OpenGlBackend();
            _initialized = true;
            return true;
        }
        catch (Exception exception)
        {
            Console.WriteLine($"[Editor] Не удалось запустить редактор: {exception.Message}");
            return false;
        }
    }

    // ---------- Кадр ----------

    /// <summary>Начало кадра: ввод, окна редактора, работа мышью в сцене. Вызывается до логики игры.</summary>
    internal void BeginFrame(float dt)
    {
        if (_game.Keyboard.RawWasPressed(Key.F1))
            Toggle();
        if (!_initialized)
            return;

        var io = ImGui.GetIO();
        // Закрытый редактор не трогает курсор игры.
        if (IsOpen)
            io.ConfigFlags &= ~ImGuiConfigFlags.NoMouseCursorChange;
        else
            io.ConfigFlags |= ImGuiConfigFlags.NoMouseCursorChange;

        // Кадр ImGui идёт всегда (иначе копились бы события ввода), но окна рисуем только открытым.
        _renderer!.NewFrame();
        _platform!.NewFrame();
        // Строки для ImGui (string → ImString) живут в общем буфере BRUTAL на один кадр:
        // его нужно очищать каждый кадр, иначе через минуту он переполняется и интерфейс ломается.
        ImString.SharedStorage.Reset();
        ImGui.NewFrame();
        _frameStarted = true;

        if (!IsOpen)
            return;

        if (_statusTimer > 0f)
            _statusTimer -= dt;

        // Мышь и клавиатура над окнами редактора — не для игры. В режиме правки — вообще не для игры.
        if (io.WantCaptureMouse || !IsPlaying)
            _game.Mouse.MarkOverUI();
        if (io.WantCaptureKeyboard || !IsPlaying)
            _game.Keyboard.CaptureForUI();

        if (Selected is { IsDestroyed: true })
            Selected = null;

        DrawWindows();

        if (!IsPlaying && !io.WantCaptureMouse)
            HandleSceneMouse();
        if (!io.WantCaptureKeyboard)
            HandleHotkeys(io.KeyCtrl);

        // Действия, меняющие список объектов, — после того как окна дорисованы.
        while (_deferred.Count > 0)
        {
            try
            {
                _deferred.Dequeue()();
            }
            catch (Exception exception)
            {
                SetStatus("Ошибка: " + exception.Message);
                Console.WriteLine($"[Editor] {exception}");
            }
        }
    }

    /// <summary>Сетка и рамка выделения — поверх сцены, но под окнами редактора.</summary>
    internal void DrawOverlay(SpriteBatch sprites)
    {
        if (!IsOpen || Scene is not { } scene)
            return;

        sprites.Begin(scene.Camera);
        if (ShowGrid && !IsPlaying)
            DrawGrid(sprites, scene.Camera);
        if (Selected is { IsDestroyed: false } selected && GetBounds(selected, out var corners, out bool screenSpace) && !screenSpace)
            DrawOutline(sprites, corners, new Color(1f, 0.75f, 0.2f), 2f / scene.Camera.Zoom);
        sprites.End();

        if (Selected is { IsDestroyed: false } hud && GetBounds(hud, out var hudCorners, out bool isScreen) && isScreen)
        {
            sprites.Begin();
            DrawOutline(sprites, hudCorners, new Color(1f, 0.75f, 0.2f), 2f);
            sprites.End();
        }
    }

    /// <summary>Конец кадра: нарисовать окна ImGui (или просто закрыть кадр).</summary>
    internal void EndFrame(bool canRender)
    {
        if (!_frameStarted)
            return;
        _frameStarted = false;
        if (IsOpen && canRender)
        {
            ImGui.Render();
            _renderer!.RenderDrawData(ImGui.GetDrawData());
        }
        else
        {
            ImGui.EndFrame();
        }
    }

    public void Dispose()
    {
        if (!_initialized)
            return;
        _initialized = false;
        try
        {
            _renderer?.Dispose();
            _platform?.Dispose();
            ImGui.DestroyContext(_context);
        }
        catch (Exception exception)
        {
            Console.WriteLine($"[Editor] Ошибка при закрытии редактора: {exception.Message}");
        }
    }

    // ---------- Играть / Стоп ----------

    private void Play()
    {
        if (Scene is not { } scene)
            return;
        if (_snapshot is null)
        {
            // Запоминаем сцену как есть — «Стоп» вернёт её.
            _snapshot = SceneSerializer.Clone(SceneSerializer.SaveScene(scene));
            _snapshotSceneType = scene.GetType();
            _snapshotPath = (scene as FileScene)?.AssetPath;
        }
        IsPlaying = true;
        _dragging = false;
        SetStatus("Игра идёт. «Пауза» — остановить, «Стоп» — вернуть сцену как была.");
    }

    private void Pause()
    {
        IsPlaying = false;
        SetStatus("Пауза. Можно смотреть и менять объекты; «Стоп» вернёт сцену как была до «Играть».");
    }

    private void Stop()
    {
        if (_snapshot is null)
        {
            IsPlaying = false;
            return;
        }
        if (_snapshotSceneType == typeof(FileScene) || _snapshotSceneType is null)
        {
            _game.LoadScene(new FileScene(_snapshot, _snapshotPath));
        }
        else if (_snapshotSceneType.GetConstructor(Type.EmptyTypes) is not null)
        {
            // Сцена, собранная кодом: перезапускаем её заново (правки из редактора к ней не прилипают).
            _game.LoadScene((Scene)Activator.CreateInstance(_snapshotSceneType)!);
        }
        _snapshot = null;
        _snapshotSceneType = null;
        _snapshotPath = null;
        IsPlaying = false;
        Selected = null;
        SetStatus("Стоп: сцена вернулась в состояние до «Играть».");
    }

    // ---------- Мышь в сцене ----------

    private void HandleSceneMouse()
    {
        if (Scene is not { } scene)
            return;
        var mouse = _game.Mouse;
        if (!mouse.IsInsideScreen)
        {
            if (!mouse.IsDown(MouseButton.Left))
                _dragging = false;
            return;
        }
        var camera = scene.Camera;
        Vector2 world = mouse.GetWorldPosition(camera);

        // Вид: ПКМ или колесо зажато — двигать; колесо — зум к курсору.
        if (mouse.IsDown(MouseButton.Right) || mouse.IsDown(MouseButton.Middle))
            camera.Position -= Rotate(mouse.Delta, camera.Rotation) / camera.Zoom;
        if (mouse.ScrollDelta != 0f)
        {
            camera.Zoom = Math.Clamp(camera.Zoom * MathF.Pow(1.15f, mouse.ScrollDelta), 0.05f, 20f);
            camera.Position += world - mouse.GetWorldPosition(camera); // точка под курсором остаётся на месте
            world = mouse.GetWorldPosition(camera);
        }

        if (mouse.WasPressed(MouseButton.Left))
        {
            var hit = Pick(world, mouse.Position);
            Selected = hit;
            _dragging = hit is not null;
            _dragMoved = false;
            _dragStartMouse = mouse.Position;
            if (hit is not null)
                _dragOffset = hit.Transform.WorldPosition - (IsScreenSpace(hit) ? mouse.Position : world);
        }

        if (_dragging)
        {
            if (!mouse.IsDown(MouseButton.Left) || Selected is null)
            {
                _dragging = false;
                return;
            }
            // Небольшой порог, чтобы простой клик не сдвигал объект.
            if (!_dragMoved && Vector2.Distance(mouse.Position, _dragStartMouse) < 3f)
                return;
            _dragMoved = true;
            Vector2 point = IsScreenSpace(Selected) ? mouse.Position : world;
            Vector2 target = point + _dragOffset;
            if (_game.Keyboard.RawIsDown(Key.LeftControl) || _game.Keyboard.RawIsDown(Key.RightControl))
                target = new Vector2(MathF.Round(target.X / 8f) * 8f, MathF.Round(target.Y / 8f) * 8f);
            Selected.Transform.WorldPosition = target;
        }
    }

    private void HandleHotkeys(bool ctrl)
    {
        if (ctrl && ImGui.IsKeyPressed(ImGuiKey.S, false))
            SaveCurrentScene();
        if (IsPlaying)
            return;
        if (Selected is { } selected)
        {
            if (ImGui.IsKeyPressed(ImGuiKey.Delete, false))
                DeleteObject(selected);
            if (ctrl && ImGui.IsKeyPressed(ImGuiKey.D, false))
                DuplicateObject(selected);
            if (!ctrl && ImGui.IsKeyPressed(ImGuiKey.F, false))
                FocusOn(selected);
        }
        if (ImGui.IsKeyPressed(ImGuiKey.Escape, false))
            Selected = null;
    }

    private void FocusOn(GameObject gameObject)
    {
        if (Scene is { } scene && !IsScreenSpace(gameObject))
            scene.Camera.Position = gameObject.Transform.WorldPosition;
    }

    // ---------- Выделение ----------

    /// <summary>Самый верхний объект под курсором: сначала интерфейс (ScreenSpace), потом мир.</summary>
    private GameObject? Pick(Vector2 world, Vector2 screen)
    {
        if (Scene is not { } scene)
            return null;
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
            Vector2 point = screenSpace ? screen : world;
            if (!Contains(corners, point))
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

    /// <summary>Четыре угла объекта (с учётом поворота): спрайт, текст, коллайдер или маленький квадрат вокруг точки.</summary>
    private bool GetBounds(GameObject gameObject, out Vector2[] corners, out bool screenSpace)
    {
        var transform = gameObject.Transform;
        Vector2 position = transform.WorldPosition;
        float rotation = transform.WorldRotation;
        Vector2 scale = Vector2.Abs(transform.WorldScale);
        screenSpace = false;
        Vector2 size;
        Vector2 pivot;

        if (gameObject.GetComponent<SpriteRenderer>() is { Texture: { } texture } sprite)
        {
            size = (sprite.Source is { } source ? new Vector2(source.Width, source.Height) : new Vector2(texture.Width, texture.Height)) * scale;
            pivot = sprite.Pivot;
            screenSpace = sprite.ScreenSpace;
        }
        else if (gameObject.GetComponent<TextRenderer>() is { } text && !string.IsNullOrEmpty(text.Text))
        {
            var font = text.Font ?? _game.Content.DefaultFont;
            float textScale = text.FontSize > 0f ? text.FontSize / font.Size : 1f;
            if (text.ScaleWithTransform)
                textScale *= MathF.Max(scale.X, scale.Y);
            size = font.MeasureString(text.Text, textScale);
            pivot = text.Pivot;
            screenSpace = text.ScreenSpace;
            rotation = 0f;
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
            size = new Vector2(16f);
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
        // Точка внутри выпуклого четырёхугольника: со всех сторон по одну сторону.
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

    // ---------- Рисование ----------

    private void DrawGrid(SpriteBatch sprites, Camera2D camera)
    {
        RectF bounds = sprites.ViewBounds;
        if (bounds.Width <= 0f || bounds.Height <= 0f)
            return;
        float step = GridStep;
        while ((bounds.Width / step) > 160f)
            step *= 2f;
        float thickness = 1f / camera.Zoom;
        var color = new Color(1f, 1f, 1f, 0.06f);
        var axis = new Color(1f, 1f, 1f, 0.18f);

        float startX = MathF.Floor(bounds.Left / step) * step;
        for (float x = startX; x <= bounds.Right; x += step)
            sprites.DrawRect(new Vector2(x, bounds.Top), new Vector2(thickness, bounds.Height), MathF.Abs(x) < 0.01f ? axis : color);
        float startY = MathF.Floor(bounds.Top / step) * step;
        for (float y = startY; y <= bounds.Bottom; y += step)
            sprites.DrawRect(new Vector2(bounds.Left, y), new Vector2(bounds.Width, thickness), MathF.Abs(y) < 0.01f ? axis : color);
    }

    private static void DrawOutline(SpriteBatch sprites, Vector2[] corners, Color color, float width)
    {
        for (int i = 0; i < 4; i++)
            DrawLine(sprites, corners[i], corners[(i + 1) % 4], color, width);
    }

    private static void DrawLine(SpriteBatch sprites, Vector2 a, Vector2 b, Color color, float width)
    {
        Vector2 delta = b - a;
        float length = delta.Length();
        if (length < 0.001f)
            return;
        sprites.Draw(sprites.Pixel, a, null, color, MathF.Atan2(delta.Y, delta.X), new Vector2(0f, 0.5f), new Vector2(length, width));
    }

    // ---------- Действия ----------

    private void Defer(Action action) => _deferred.Enqueue(action);

    private void SetStatus(string text)
    {
        _status = text;
        _statusTimer = 6f;
    }

    private GameObject? CreateObject(string name, Action<GameObject>? setup = null)
    {
        if (Scene is not { } scene)
            return null;
        var gameObject = scene.CreateGameObject(name);
        gameObject.Transform.Position = IsScreenSpaceName(name) ? new Vector2(40f) : scene.Camera.Position;
        setup?.Invoke(gameObject);
        Selected = gameObject;
        return gameObject;
    }

    private static bool IsScreenSpaceName(string name) => name == "Надпись UI";

    private void DeleteObject(GameObject gameObject)
    {
        Defer(() =>
        {
            gameObject.Destroy();
            if (ReferenceEquals(Selected, gameObject))
                Selected = null;
        });
    }

    private void DuplicateObject(GameObject gameObject)
    {
        if (Scene is not { } scene)
            return;
        Defer(() =>
        {
            var copy = SceneSerializer.Instantiate(scene, SceneSerializer.Clone(SceneSerializer.SavePrefab(gameObject)),
                gameObject.Transform.Position + new Vector2(16f, 16f), gameObject.Transform.Parent?.GameObject);
            if (copy is not null)
            {
                copy.Name = gameObject.Name;
                Selected = copy;
            }
        });
    }

    private static Vector2 Rotate(Vector2 v, float angle)
    {
        if (angle == 0f)
            return v;
        var (sin, cos) = MathF.SinCos(angle);
        return new Vector2(v.X * cos - v.Y * sin, v.X * sin + v.Y * cos);
    }

    private static float2 ToF2(Vector2 v) => new(v.X, v.Y);

    private static Vector2 FromF2(float2 v) => new(v.X, v.Y);

    private static float4 ToF4(Color c) => new(c.R, c.G, c.B, c.A);

    private static Color FromF4(float4 v) => new(v.X, v.Y, v.Z, v.W);
}
