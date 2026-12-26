using System.Numerics;
using System.Text.Json.Nodes;
using Brutal.ImGuiApi;
using Engine;
using Engine.Graphics;
using Engine.Project;
using Engine.Scenes;
using Engine.Serialization;

namespace OwlEditor;

/*
 * Рабочее место с открытым проектом. Здесь живут две игры:
 * игра правки — сцена как данные (свой код не работает), и игра, запущенная кнопкой «Играть», —
 * копия сцены, в которой работают скрипты. «Стоп» просто выбрасывает вторую: правки не теряются.
 * Окна редактора — в остальных частях класса (Workspace.*.cs).
 */
internal sealed partial class Workspace : IDisposable
{
    private const int UndoLimit = 100;

    private readonly EditorApp _app;
    private readonly Queue<Action> _deferred = new();
    private readonly ScriptCompiler _scripts;
    private readonly FileSystemWatcher? _watcher;
    private readonly ProjectState _state;

    private ProjectGame _editGame;
    private ProjectGame? _playGame;
    private double _playAccumulator;
    private bool _stepOnce;
    private bool _profileStepThisFrame;
    private ProjectGame? _frameTimingGame;

    private bool _sceneLoaded;
    private volatile bool _scriptsChanged;
    private double _scriptsChangedAt;
    private double _time;
    private bool _disposed;

    // Отмена и повтор: снимки сцены в JSON.
    private readonly List<string> _undo = new();
    private readonly List<string> _redo = new();
    private string? _baseline;
    private string? _savedJson;
    private bool _wasAnyItemActive;

    // Выделение в режиме правки (во время игры выделяются объекты игры).
    private GameObject? _editSelection;

    // Скрипт, который добавить на объект после компиляции («Добавить компонент → Новый скрипт»).
    private (string TypeName, int ObjectIndex)? _pendingScriptComponent;

    // Действие, отложенное до ответа «Сохранить изменения?».
    private Action? _afterConfirm;
    private bool _openConfirm;

    public Workspace(EditorApp app, string folder)
    {
        _app = app;
        ProjectDir = Path.GetFullPath(folder);
        SettingsPath = Path.Combine(ProjectDir, ProjectSettings.FileName);
        CsprojPath = ProjectFiles.FindCsproj(ProjectDir)
            ?? throw new InvalidOperationException("в папке нет .csproj — это не проект Polar Owl Engine");
        Project = ProjectSettings.Load(SettingsPath);
        Language = ScriptLanguage.Find(Project.ScriptLanguage);
        _mode3D = Project.Template == "3d";
        if (!File.Exists(SettingsPath))
        {
            Project.Name = Path.GetFileName(ProjectDir);
            Project.Save(SettingsPath);
        }
        ProjectFiles.EnsureEngineImport(CsprojPath);
        ProjectFiles.EnsureBuildScripts(ProjectDir);
        AssemblyName = ProjectFiles.GetAssemblyName(CsprojPath);

        AssetsDir = Path.Combine(ProjectDir, "Assets");
        ScriptsDir = Path.Combine(ProjectDir, "Scripts");
        Directory.CreateDirectory(AssetsDir);
        Directory.CreateDirectory(ScriptsDir);

        _state = ProjectState.Load(ProjectDir);
        _showGrid = _state.ShowGrid;
        _showColliders = _state.ShowColliders;
        _sceneCamera.Position = _state.CameraPosition;
        _sceneCamera.Zoom = Math.Clamp(_state.CameraZoom, 0.02f, 50f);
        _browserFolder = _state.BrowserFolder is { } saved && Directory.Exists(saved) && IsInsideProject(saved) ? saved : AssetsDir;

        _editGame = CreateGame();
        _scripts = new ScriptCompiler(ProjectDir, CsprojPath, AssemblyName);
        _scripts.StartBuild();
        _watcher = CreateWatcher();

        EditorLog.Info($"Открыт проект «{Project.Name}»: {ProjectDir}");
        UpdateTitle();
    }

    public string ProjectDir { get; }

    public string SettingsPath { get; }

    public string CsprojPath { get; }

    public string AssetsDir { get; }

    public string ScriptsDir { get; }

    private ScriptLanguage Language { get; }

    public string AssemblyName { get; }

    public ProjectSettings Project { get; private set; }

    /* Идёт игра (нажато «Играть»). */
    public bool IsPlaying => _playGame is not null;

    /* Игра на паузе. */
    public bool IsPaused { get; private set; }

    internal bool IsStressTesting => Testing;

    /* Есть несохранённые изменения сцены. */
    public bool IsDirty => _baseline is not null && _baseline != _savedJson;

    /* Сцена, открытая для правки (путь внутри Assets) или null — ещё не сохранялась. */
    public string? ScenePath { get; private set; }

    /* Выделенный объект (в игре правки или в запущенной игре). */
    public GameObject? Selected { get; set; }

    private Scene? EditScene => _editGame.Scene;

    private Game ActiveGame => _playGame ?? _editGame;

    private Scene? ActiveScene => ActiveGame.Scene;

    // ---------- Кадр ----------

    /* Один кадр редактора: скрипты, игра, окна, отрисовка сцены и игры в текстуры. */
    public void Frame(float dt)
    {
        _time += dt;
        if (Selected is { IsDestroyed: true })
            Selected = null;

        _frameTimingGame = null;
        using (CpuProfiler.Scope("Editor.ScriptReload")) PollScripts();
        var timingGame = _playGame;
        bool timingPaused = IsPaused;
        _profileStepThisFrame = timingGame != null && timingPaused && _stepOnce;
        bool measureProfile = PrepareProfileFrame();
        bool measureUpdate = measureProfile || timingGame != null;
        long updateStart = measureUpdate ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
        long allocated = measureProfile ? GC.GetAllocatedBytesForCurrentThread() : 0;
        using (CpuProfiler.Scope("Editor.Game.Update")) UpdateGame(dt);
        _updateMs = measureUpdate ? System.Diagnostics.Stopwatch.GetElapsedTime(updateStart).TotalMilliseconds : 0;
        _updateAlloc = measureProfile ? GC.GetAllocatedBytesForCurrentThread() - allocated : 0;

        using (CpuProfiler.Scope("Editor.UI"))
        {
            DrawDockSpace();
            DrawMainMenu();
            using (CpuProfiler.Scope("Editor.UI.Hierarchy")) DrawHierarchy();
            using (CpuProfiler.Scope("Editor.UI.Inspector")) DrawInspector();
            DrawSceneView();
            DrawGameView();
            using (CpuProfiler.Scope("Editor.Profiler.Panel")) DrawDiagnostics();
            using (CpuProfiler.Scope("Editor.UI.ProjectBrowser")) DrawProjectBrowser();
            DrawConsole();
            DrawProjectSettings();
            DrawDialogs();
            HandleHotkeys();
        }

        using (CpuProfiler.Scope("Editor.Deferred"))
        {
            RunDeferred();
            TrackUndo();
            AutoSave();
        }
        using (CpuProfiler.Scope("Editor.Render.Views")) RenderViews();
        using (CpuProfiler.Scope("Editor.Stress")) RunStressFrame();
        using (CpuProfiler.Scope("Editor.Game.EndInput")) EndGameInput();
        using (CpuProfiler.Scope("Editor.WindowTitle")) UpdateTitle();
        if (timingGame != null && ReferenceEquals(timingGame, _playGame) && timingPaused == IsPaused)
            _frameTimingGame = timingGame;
    }

    // Вызывается хостом после отрисовки ImGui, SwapBuffers и ожиданий текущего кадра.
    internal void CompleteFrameTiming(double wallSeconds, double? swapMs = null, double? backgroundWaitMs = null,
        CpuProfileFrame? detail = null, long? detailAllocated = null)
    {
        FinalizeProfileFrame(wallSeconds * 1000, swapMs, backgroundWaitMs, detail, detailAllocated);
        if (_frameTimingGame is { } game && ReferenceEquals(game, _playGame))
            game.Time.RecordFrameTiming(wallSeconds, _updateMs, _cpuMs, singleFrame: IsPaused);
        _frameTimingGame = null;
    }

    private long _nextSave = Environment.TickCount64 + 60000;
    private string? _lastSnapshot;
    private string? _lastPath;
    private string SnapshotPath => Path.Combine(ProjectDir, ".owl-recovery", ScenePath ?? "untitled") + ".autosave";

    private void AutoSave()
    {
        if (IsPlaying || !_sceneLoaded || Environment.TickCount64 < _nextSave)
            return;
        _nextSave = Environment.TickCount64 + 60000;
        try
        {
            CommitUndo();
            if (!IsDirty || _baseline is null || (_lastPath == SnapshotPath && _lastSnapshot == _baseline))
                return;
            SceneSerializer.WriteFile(SnapshotPath, _baseline);
            _lastSnapshot = _baseline;
            _lastPath = SnapshotPath;
        }
        catch (Exception ex)
        {
            EditorLog.Error("Автосохранение: " + ex.Message);
        }
    }

    private void Recover(string path)
    {
        string json = File.ReadAllText(path);
        if (JsonNode.Parse(json) is not JsonObject)
            throw new InvalidDataException("Неверный формат сцены");
        string previous = CurrentJson();
        LoadEditScene(json, ScenePath, keepSelection: false);
        _undo.Add(previous);
        _redo.Clear();
        _baseline = CurrentJson();
        Selected = null;
        EditorLog.Info("Копия открыта. Проверьте сцену перед сохранением.");
    }

    private void RunDeferred()
    {
        while (_deferred.Count > 0)
        {
            try
            {
                _deferred.Dequeue()();
            }
            catch (Exception exception)
            {
                EditorLog.Error("Ошибка: " + exception.Message);
                EditorLog.Info(exception.ToString());
            }
        }
    }

    /* Сделать после того, как окна дорисованы (действия, меняющие список объектов). */
    private void Defer(Action action) => _deferred.Enqueue(action);

    private void UpdateTitle()
    {
        string scene = ScenePath is { } path ? Path.GetFileNameWithoutExtension(path) : "новая сцена";
        string dirty = IsDirty ? "*" : "";
        string mode = IsPlaying ? (IsPaused ? "  [пауза]" : "  [игра]") : "";
        _app.SetTitle($"{Project.Name} — {scene}{dirty}{mode} — Polar Owl Engine");
    }

    // ---------- Игры ----------

    private ProjectGame CreateGame()
    {
        var game = new ProjectGame(Project, forEditor: true)
        {
            Window = _app.Window,
            Sprites = _app.Sprites,
        };
        var config = game.Config;
        game.Screen = new ScreenScaler(config.Width, config.Height, config.IntegerScaling);
        game.Mouse.ScreenSize = new Vector2(config.Width, config.Height);
        game.Content.RootDirectory = AssetsDir; // полный путь: ресурсы прямо из папки проекта
        return game;
    }

    /* Логика кадра: в игре — всё как в настоящей игре; в правке — только смена сцены и уборка. */
    private void UpdateGame(float dt)
    {
        if (_playGame is not { } game)
        {
            _editGame.ApplyPendingScene();
            EditScene?.EditorFlush();
            return;
        }

        UpdateGameMouse(game);
        try
        {
            var previousScene = game.Scene;
            game.ApplyPendingScene();
            if (!ReferenceEquals(previousScene, game.Scene)) game.Time.ResetFrameTiming();
            bool run = !IsPaused || _stepOnce;
            if (!run)
                return;
            double frame = _stepOnce ? game.Config.FixedStep : GameTime.ClampSimulationDelta(dt, game.Config.MaxFrameTime);
            _stepOnce = false;

            game.UICursorRequest = null;
            game.UpdateOverlayUI((float)frame);
            if (!game.SceneFrozen)
                game.Scene?.UpdateUI((float)frame);

            game.AdvanceSimulation(frame, ref _playAccumulator);
            game.Time.FrameCount++;
            if (game.QuitRequested)
                Defer(Stop); // игра сама попросила закрыться (Game.Quit) — это «Стоп»
        }
        catch (Exception exception)
        {
            ReportGameException(exception);
        }
    }

    /* Ошибка в коде игры: показать в консоли и поставить игру на паузу (чтобы не сыпались одинаковые). */
    private void ReportGameException(Exception exception)
    {
        IsPaused = true;
        _stepOnce = false;
        _playGame?.Time.ResetFrameTiming();
        EditorLog.Error($"Ошибка в игре: {exception.GetType().Name}: {exception.Message}");
        EditorLog.Add(LogLevel.Error, exception.StackTrace ?? "");
        EditorLog.Warning("Игра на паузе. Исправь скрипт и нажми «Стоп» (или продолжи кнопкой «Играть»).");
    }

    public void Play()
    {
        if (_playGame is { } running)
        {
            if (IsPaused) running.Time.ResetFrameTiming();
            IsPaused = false;
            _stepOnce = false;
            return;
        }
        if (_scriptsChanged || _scriptsPending || _scripts.IsBuilding)
        {
            EditorLog.Warning("Подожди: скрипты ещё компилируются.");
            return;
        }
        if (_scripts.HasErrors)
            EditorLog.Warning("В скриптах ошибки — играю со старой версией скриптов.");
        if (EditScene is not { } scene)
            return;

        CommitUndo();
        var data = SceneSerializer.Clone(SceneSerializer.SaveScene(scene));
        var game = CreateGame();
        game.Audio.Initialize();
        game.ClearColor = _editGame.ClearColor;
        // Скрипты на слое Unity (MonoBehaviour): [RuntimeInitializeOnLoadMethod], Time, мышь, Application.quitting.
        ProjectGame.AttachUnityCompat(game, _scripts.Assembly);
        game.LoadScene(new FileScene(data, ScenePath));
        _playGame = game;
        _playAccumulator = 0;
        _stepOnce = false;
        IsPaused = false;
        _editSelection = Selected;
        Selected = null;
        _focusGameView = true;
        EditorLog.Info("▶ Игра запущена. Клик по окну «Игра» — управление; Ctrl+P — стоп.");
    }

    public void TogglePause()
    {
        if (_playGame is { } game)
        {
            IsPaused = !IsPaused;
            _stepOnce = false;
            game.Time.ResetFrameTiming();
        }
    }

    /* Один шаг игры на паузе. */
    public void Step()
    {
        if (_playGame is not { } game)
            return;
        if (!IsPaused) game.Time.ResetFrameTiming();
        IsPaused = true;
        _stepOnce = true;
    }

    public void Stop()
    {
        if (_playGame is not { } game)
            return;
        _playGame = null;
        _stepOnce = false;
        game.CloseRuntime(() => UnityEngine.UnityRuntime.Detach(game));
        IsPaused = false;
        Selected = _editSelection is { IsDestroyed: false } ? _editSelection : null;
        _editSelection = null;
        _focusSceneView = true;
        _app.Window.SetUICursor(null);
        EditorLog.Info("■ Игра остановлена — сцена как до запуска.");
    }

    // ---------- Сцены ----------

    /* Загрузить сцену для правки из JSON. Выделение сохраняется по номеру объекта. */
    private void LoadEditScene(JsonObject data, string? path, bool keepSelection)
    {
        int selected = keepSelection ? IndexOf(Selected) : -1;
        var scene = new FileScene(data, path) { EditMode = true };
        _editGame.LoadScene(scene);
        _editGame.ApplyPendingScene();
        if (!keepSelection && scene.FindComponent<Model3D>() != null) _mode3D = true;
        Selected = ObjectAt(selected);
        _sceneLoaded = true;
    }

    private void LoadEditScene(string json, string? path, bool keepSelection) =>
        LoadEditScene(JsonNode.Parse(json) as JsonObject ?? new JsonObject(), path, keepSelection);

    /* Открыть сцену из Assets (с вопросом о несохранённых изменениях). */
    public void OpenScene(string relativePath) => ConfirmDiscard(() => OpenSceneNow(relativePath));

    private void OpenSceneNow(string relativePath)
    {
        if (IsPlaying)
            Stop();
        string full = Path.Combine(AssetsDir, relativePath);
        if (!File.Exists(full))
        {
            EditorLog.Error("Нет файла сцены: " + full);
            return;
        }
        try
        {
            string text = File.ReadAllText(full);
            LoadEditScene(text, relativePath, keepSelection: false);
        }
        catch (Exception exception)
        {
            EditorLog.Error($"Сцена «{relativePath}» не открылась: {exception.Message}");
            return;
        }
        ScenePath = relativePath;
        Selected = null;
        ResetUndo();
        if (EditScene is { } scene)
        {
            _sceneCamera.Position = scene.Camera.Position;
            _sceneCamera.Zoom = 1f;
        }
        _state.LastScene = relativePath;
        _state.Save(ProjectDir);
        EditorLog.Info("Открыта сцена " + relativePath);
    }

    /* Новая пустая сцена. */
    public void NewScene() => ConfirmDiscard(() =>
    {
        if (IsPlaying)
            Stop();
        _editGame.ClearColor = new Color(0.106f, 0.122f, 0.165f);
        LoadEditScene(new JsonObject(), null, keepSelection: false);
        ScenePath = null;
        Selected = null;
        ResetUndo();
        _savedJson = null; // новая сцена «не сохранена», пока её не сохранят
        _sceneCamera.Position = Vector2.Zero;
        _sceneCamera.Zoom = 1f;
    });

    /* Сохранить сцену (Ctrl+S). Новая сцена — спросить путь. */
    public void SaveScene()
    {
        if (ScenePath is { } path)
            SaveSceneAs(path);
        else
            OpenSaveAs();
    }

    private void SaveSceneAs(string relativePath)
    {
        if (IsPlaying)
        {
            EditorLog.Warning("Сначала нажми «Стоп»: сохраняется сцена, а не её состояние посреди игры.");
            return;
        }
        if (EditScene is not { } scene)
            return;
        relativePath = NormalizeAssetPath(relativePath, ".scene");
        try
        {
            string json = SceneSerializer.ToJson(SceneSerializer.SaveScene(scene));
            SceneSerializer.WriteFile(Path.Combine(AssetsDir, relativePath), json);
            ScenePath = relativePath;
            if (scene is FileScene file)
                file.AssetPath = relativePath;
            _baseline = json;
            _savedJson = json;
            _state.LastScene = relativePath;
            _state.Save(ProjectDir);
            if (string.IsNullOrWhiteSpace(Project.StartScene) || !File.Exists(Path.Combine(AssetsDir, Project.StartScene)))
            {
                Project.StartScene = relativePath; // первая сохранённая сцена — стартовая
                SaveProjectSettings();
            }
            RefreshBrowser();
            EditorLog.Info("Сцена сохранена: " + relativePath);
        }
        catch (Exception exception)
        {
            EditorLog.Error("Не удалось сохранить сцену: " + exception.Message);
        }
    }

    /*
     * Если есть несохранённые изменения — спросить «Сохранить?», потом выполнить действие.
     * Иначе выполнить сразу.
     */
    public void ConfirmDiscard(Action action)
    {
        if (!IsDirty)
        {
            action();
            return;
        }
        _afterConfirm = action;
        _openConfirm = true;
    }

    private void SaveProjectSettings()
    {
        try
        {
            Project.Save(SettingsPath);
            ProjectFiles.UpdateProductInfo(CsprojPath, Project.Name, Project.Company, Project.Version);
        }
        catch (Exception exception)
        {
            EditorLog.Error("Не удалось сохранить настройки проекта: " + exception.Message);
        }
    }

    /* Разрешение игры поменялось — игру правки пересоздать с новыми настройками. */
    private void RecreateEditGame()
    {
        if (IsPlaying)
            Stop();
        string? json = EditScene is { } scene ? SceneSerializer.ToJson(SceneSerializer.SaveScene(scene)) : null;
        var clear = _editGame.ClearColor;
        _editGame.UnloadScene();
        _editGame.Content.Unload();
        _editGame = CreateGame();
        _editGame.ClearColor = clear;
        if (json is not null)
            LoadEditScene(json, ScenePath, keepSelection: true);
    }

    // ---------- Отмена ----------

    private string CurrentJson() =>
        EditScene is { } scene ? SceneSerializer.ToJson(SceneSerializer.SaveScene(scene)) : "";

    private void ResetUndo()
    {
        _undo.Clear();
        _redo.Clear();
        _baseline = CurrentJson();
        _savedJson = _baseline;
    }

    /*
     * Запомнить шаг для «Отменить», если сцена изменилась. Вызывается после действий и когда
     * закончилось редактирование поля (отпустили мышь, ушли из поля ввода).
     */
    private void CommitUndo()
    {
        if (IsPlaying || !_sceneLoaded || EditScene is null)
            return;
        string now = CurrentJson();
        if (_baseline is null)
        {
            _baseline = now;
            return;
        }
        if (now == _baseline)
            return;
        _undo.Add(_baseline);
        if (_undo.Count > UndoLimit)
            _undo.RemoveAt(0);
        _redo.Clear();
        _baseline = now;
    }

    private void TrackUndo()
    {
        bool active = ImGui.IsAnyItemActive();
        if (_wasAnyItemActive && !active)
            CommitUndo();
        _wasAnyItemActive = active;
    }

    public bool CanUndo => !IsPlaying && _undo.Count > 0;

    public bool CanRedo => !IsPlaying && _redo.Count > 0;

    public void Undo()
    {
        if (IsPlaying)
            return;
        CommitUndo();
        if (_undo.Count == 0 || _baseline is null)
            return;
        _redo.Add(_baseline);
        _baseline = _undo[^1];
        _undo.RemoveAt(_undo.Count - 1);
        LoadEditScene(_baseline, ScenePath, keepSelection: true);
    }

    public void Redo()
    {
        if (IsPlaying || _redo.Count == 0 || _baseline is null)
            return;
        _undo.Add(_baseline);
        _baseline = _redo[^1];
        _redo.RemoveAt(_redo.Count - 1);
        LoadEditScene(_baseline, ScenePath, keepSelection: true);
    }

    // ---------- Скрипты ----------

    private FileSystemWatcher? CreateWatcher()
    {
        try
        {
            var watcher = new FileSystemWatcher(ProjectDir)
            {
                IncludeSubdirectories = true,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.DirectoryName,
            };
            watcher.Filters.Add("*.cs");
            if (Language != ScriptLanguage.Default) watcher.Filters.Add("*" + Language.Extension);
            if (Language.Extension is ".c" or ".cpp") watcher.Filters.Add("*.h");
            if (Language.Extension == ".cpp") watcher.Filters.Add("*.hpp");
            FileSystemEventHandler changed = (_, e) => OnScriptFileChanged(e.FullPath);
            watcher.Changed += changed;
            watcher.Created += changed;
            watcher.Deleted += changed;
            watcher.Renamed += (_, e) => OnScriptFileChanged(e.FullPath);
            watcher.EnableRaisingEvents = true;
            return watcher;
        }
        catch (Exception exception)
        {
            EditorLog.Warning("Слежение за скриптами не запустилось: " + exception.Message + ". Пересобирай вручную: Ctrl+R.");
            return null;
        }
    }

    private void OnScriptFileChanged(string path)
    {
        string relative = Path.GetRelativePath(ProjectDir, path);
        string first = relative.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)[0];
        if (first is "bin" or "obj" or "Build" or ".owl")
            return;
        _scriptsChanged = true; // поток слежения — сам кадр разберётся
    }

    /* Пересобрать скрипты (Ctrl+R). */
    public void RebuildScripts()
    {
        if (IsPlaying)
        {
            EditorLog.Warning("Скрипты пересоберутся после «Стоп».");
            _scriptsChanged = true;
            return;
        }
        _scripts.StartBuild();
    }

    private void PollScripts()
    {
        if (_scriptsChanged)
        {
            _scriptsChanged = false;
            _scriptsChangedAt = _time;
            _scriptsPending = true;
        }
        // Пересобираем, когда скрипты перестали меняться и окно редактора снова в фокусе.
        if (_scriptsPending && !IsPlaying && !_scripts.IsBuilding && _time - _scriptsChangedAt > 0.6 && _app.Window.IsFocused)
        {
            _scriptsPending = false;
            _scripts.StartBuild();
        }

        bool loaded = _scripts.Poll(out bool finished);
        if (!finished)
            return;

        if (!_sceneLoaded)
        {
            OpenFirstScene();
        }
        else if (loaded && EditScene is not null && !IsPlaying)
        {
            // Новые типы компонентов: сцену через JSON — в новые объекты.
            string json = CurrentJson();
            LoadEditScene(json, ScenePath, keepSelection: true);
            _baseline ??= json;
        }
        _inspectorFields.Clear();
        _scriptFiles = null;

        if (loaded && _pendingScriptComponent is { } pending)
        {
            _pendingScriptComponent = null;
            var type = ComponentRegistry.FindType(pending.TypeName);
            if (type is not null && ObjectAt(pending.ObjectIndex) is { } target)
            {
                target.AddComponent((Component)Activator.CreateInstance(type)!);
                Selected = target;
                CommitUndo();
                EditorLog.Info($"Скрипт {type.Name} добавлен на «{target.Name}».");
            }
        }
    }

    private bool _scriptsPending;

    /* Первая сцена после открытия проекта (когда скрипты уже скомпилированы). */
    private void OpenFirstScene()
    {
        string? path = _state.LastScene is { } last && File.Exists(Path.Combine(AssetsDir, last)) ? last
            : File.Exists(Path.Combine(AssetsDir, Project.StartScene)) ? Project.StartScene
            : null;
        var camera = _sceneCamera.Position;
        float zoom = _sceneCamera.Zoom;
        if (path is not null)
        {
            OpenSceneNow(path);
            if (_state.LastScene == path)
            {
                _sceneCamera.Position = camera; // вид — как был в прошлый раз
                _sceneCamera.Zoom = zoom;
            }
        }
        else
        {
            LoadEditScene(new JsonObject(), null, keepSelection: false);
            ResetUndo();
            _savedJson = null;
        }
        _sceneLoaded = true;
    }

    // ---------- Объекты ----------

    private int IndexOf(GameObject? gameObject)
    {
        if (gameObject is null || EditScene is not { } scene)
            return -1;
        int index = 0;
        foreach (var item in scene.Objects)
        {
            if (item.IsDestroyed)
                continue;
            if (ReferenceEquals(item, gameObject))
                return index;
            index++;
        }
        return -1;
    }

    private GameObject? ObjectAt(int index)
    {
        if (index < 0 || EditScene is not { } scene)
            return null;
        foreach (var item in scene.Objects)
        {
            if (item.IsDestroyed)
                continue;
            if (index-- == 0)
                return item;
        }
        return null;
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        try
        {
            Stop();
            _state.ShowGrid = _showGrid;
            _state.ShowColliders = _showColliders;
            _state.CameraPosition = _sceneCamera.Position;
            _state.CameraZoom = _sceneCamera.Zoom;
            _state.BrowserFolder = _browserFolder;
            _state.Save(ProjectDir);
            _watcher?.Dispose();
            _editGame.UnloadScene();
            _editGame.Content.Unload();
            DisposeThumbnails();
            RestoreSync();
            _stress?.Dispose();
            _stressTarget.Dispose();
            _gpu.Dispose();
            _sceneTarget.Dispose();
            _gameTarget.Dispose();
            _scripts.Unload();
            _app.Sprites.SetScreenSize(1280, 720);
        }
        catch (Exception exception)
        {
            EditorLog.Warning("Ошибка при закрытии проекта: " + exception.Message);
        }
    }

    /* Путь внутри папки проекта? */
    private bool IsInsideProject(string path)
    {
        string full = Path.GetFullPath(path);
        return full.StartsWith(ProjectDir, StringComparison.OrdinalIgnoreCase);
    }

    private static string NormalizeAssetPath(string path, string extension)
    {
        path = path.Trim().Replace('\\', '/').TrimStart('/');
        if (path.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase))
            path = path["Assets/".Length..];
        if (path.Length == 0)
            path = "new" + extension;
        if (!path.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
            path += extension;
        return string.Join('/', path.Split('/').Where(part => part.Length > 0 && part != ".." && part != "."));
    }
}
