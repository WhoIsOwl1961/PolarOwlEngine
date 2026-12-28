using System.Diagnostics;
using Brutal.ImGuiApi;
using Engine;
using Engine.Graphics;
using float2 = Brutal.Numerics.float2;

namespace OwlEditor;

internal sealed partial class Workspace
{
    private readonly PerfHistory _history = new();
    private double _updateMs;
    private long _updateAlloc, _triangles;
    private int _sprites, _lastWidth, _lastHeight;
    private bool _frozen, _stressOpen, _wasPlaying;
    private bool _cpuDetail, _allCpuScopes, _onlyScripts;
    private readonly PerfSelection _profileSelection = new(), _stressSelection = new();
    internal bool ShouldCaptureCpuDetail => _cpuDetail &&
        ((Testing && _stressOpen) || (_profiling && !_frozen && !Testing &&
         (!IsPaused || _stepOnce) && _gameWidth > 0 && _gameHeight > 0));
    private Engine.Scenes.Scene? _profileScene;
    private Game? _preparedProfileGame;
    private bool _profileContextKnown, _profileEligible, _profilePrepared, _profileClearOnResume;
    private bool _profileTransitionFrame;
    private long _profileEpoch = 1, _profileFrameId, _preparedEpoch;
    private PerfFrame? _stagedProfileFrame;
    private string? _report;
    private StressScene? _stress;
    private RenderTarget _stressTarget = new();
    private bool? _savedVsync;
    private readonly Queue<(int Kind,int Resolution)> _pendingRuns = new();
    private readonly List<string> _results = new();
    private int _scenario, _resolution, _runCount;
    private string _lastResult = "";
    private bool Testing => _stress != null || _pendingRuns.Count > 0;

    private void InvalidateProfile()
    {
        _profileEpoch++;
        _profilePrepared = false;
        _profileTransitionFrame = false;
        _preparedProfileGame = null;
        _stagedProfileFrame = null;
    }

    private bool SyncProfileContext(bool keepPreparedSceneTransition = false)
    {
        var scene = ActiveScene;
        bool eligible = _profiling && !_frozen && !Testing &&
            (!IsPaused || _profileStepThisFrame) && _gameWidth > 0 && _gameHeight > 0;
        bool sceneChanged = !ReferenceEquals(scene, _profileScene);
        bool hostChanged = IsPlaying != _wasPlaying || _lastWidth != _gameWidth || _lastHeight != _gameHeight;
        bool changed = !_profileContextKnown || sceneChanged || hostChanged;
        bool keepTransition = keepPreparedSceneTransition && sceneChanged && !hostChanged &&
            _profileContextKnown && eligible && _profileEligible && _profilePrepared &&
            _preparedEpoch == _profileEpoch && ReferenceEquals(_preparedProfileGame, ActiveGame);
        if (changed || eligible != _profileEligible) InvalidateProfile();
        if (changed)
        {
            _profileContextKnown = true;
            _profileScene = scene;
            _lastWidth = _gameWidth;
            _lastHeight = _gameHeight;
            _wasPlaying = IsPlaying;
            // In particular, keep the frozen snapshot when the viewport is resized
            // or hidden. Begin a fresh capture when it becomes eligible again.
            _profileClearOnResume = true;
        }
        if (eligible && _profileClearOnResume)
        {
            _history.Clear();
            _profileSelection.Reset();
            _profileClearOnResume = false;
        }
        _profileEligible = eligible;
        if (keepTransition)
        {
            // Загрузка уже попала в CPU-замер этого кадра, а GPU-запрос начнётся в новой эпохе.
            _profilePrepared = _profileTransitionFrame = true;
            _preparedEpoch = _profileEpoch;
            _preparedProfileGame = ActiveGame;
        }
        return eligible;
    }

    private bool PrepareProfileFrame()
    {
        _stagedProfileFrame = null;
        _profileTransitionFrame = false;
        _profilePrepared = SyncProfileContext();
        _preparedEpoch = _profileEpoch;
        _preparedProfileGame = _profilePrepared ? ActiveGame : null;
        return _profilePrepared;
    }

    private void ResetProfile()
    {
        _history.Clear();
        _profileSelection.Reset();
        InvalidateProfile();
    }

    private void RecordGameFrame(long bytes, long frameId)
    {
        using var sample = CpuProfiler.Scope("Editor.Profiler.CollectCounters");
        if (!_profilePrepared || _preparedEpoch != _profileEpoch) return;
        var scene = ActiveScene;
        var physics = scene?.HasPhysics == true ? scene.Physics : null;
        _stagedProfileFrame = new(0, _updateMs, _cpuMs, null, bytes, _calls, _sprites, _triangles,
            scene?.ObjectCount ?? 0, physics?.BodyCount ?? 0, physics?.StepMs ?? 0,
            _ramBytes, PerfFrame.EstimatedBytes, frameId, _profileEpoch, Scope:
            _profileTransitionFrame ? "editor-scene-transition" :
                IsPlaying ? (_profileStepThisFrame ? "editor-step" : "editor-play") : "editor-edit",
            Width: _gameWidth, Height: _gameHeight, Geometry: RenderStats.Capture(scene?.FrameRenderer));
    }

    // Called at the end of the SAME editor loop, after swap/idle time has been measured.
    private void FinalizeProfileFrame(double elapsedMs, double? swapMs, double? backgroundWaitMs,
        CpuProfileFrame? detail, long? detailAllocated)
    {
        // A detail toggle, freeze/reset, or context switch during the loop cannot
        // attach a stale snapshot: the staged row has already been invalidated.
        if (!_cpuDetail) { detail = null; detailAllocated = null; }
        if (_stagedProfileFrame is { } f && f.Epoch == _profileEpoch)
            _history.Add(f with { Ms = elapsedMs, Swap = swapMs, BackgroundWait = backgroundWaitMs,
                Detail = detail, DetailAllocated = detailAllocated });
        _stagedProfileFrame = null;
        _gpu.Poll(_history, _profileEpoch);
        if (_stress == null) return;
        try
        {
            _stress.CompleteFrame(elapsedMs, swapMs, backgroundWaitMs, detail, detailAllocated);
            FinishStressIfDone();
        }
        catch (Exception ex)
        {
            _lastResult = "Ошибка теста: " + ex.Message;
            EditorLog.Error(_lastResult);
            StopStress();
        }
    }

    private static string TimeText(double? ms) => ms?.ToString("F2") ?? "—";
    private static string NumberText(long? value) => value?.ToString("N0") ?? "—";
    private void SaveReport(string label, IEnumerable<string> lines)
    {
        try
        {
            _report = PerfHistory.Save(label,lines);
            Console.WriteLine(_report);
        }
        catch (Exception ex) { _report = "Ошибка записи: " + ex.Message; EditorLog.Error(_report); }
    }

    private void SaveCaptureReport(string label, PerfHistory history)
    {
        string? frames = null;
        try
        {
            DateTime stamp = DateTime.Now;
            frames = PerfHistory.Save(label, history.Rows(), stamp);
            _report = frames;
            if (history.CpuDetailSamples > 0)
                _report += "\n" + PerfHistory.Save(label + "-CPU", history.CpuRows(), stamp);
            Console.WriteLine(_report);
        }
        catch (Exception ex)
        {
            _report = (frames == null ? "" : frames + "\n") + "Ошибка записи: " + ex.Message;
            EditorLog.Error(_report);
        }
    }

    private static void Graph(PerfHistory history, PerfSelection selection, bool fit = false)
    {
        var draw = ImGui.GetWindowDrawList();
        var p = ImGui.GetCursorScreenPos();
        float width = Math.Max(20, ImGui.GetContentRegionAvail().X);
        var size = new float2(width, 88);
        var end = new float2(p.X + width, p.Y + 88);
        draw.AddRectFilled(in p, in end, Gui.Rgba(.055f,.065f,.085f));
        int n = Math.Min(240, history.Count);
        float ceiling = (float)Math.Clamp(history.Mean * 2, 25, 200);
        float step = width / (fit ? Math.Max(1, n) : 240);
        int selected = selection.ResolveAge(history);
        for (int i = 0; i < n; i++)
        {
            float ms = (float)history[i].Ms;
            float x = end.X - (i + 1) * step;
            var a = new float2(x, end.Y - 88 * Math.Min(1, ms / ceiling));
            var b = new float2(x + step, end.Y);
            if (selection.Pinned && selected == i)
            {
                var top = new float2(x, p.Y);
                draw.AddRectFilled(in top, in b, Gui.Rgba(.22f,.33f,.49f));
            }
            draw.AddRectFilled(in a, in b, ms > 16.667f ? Gui.Rgba(1,.48f,.23f) : Gui.Rgba(.18f,.76f,.69f));
            if (selection.Pinned && selected == i)
            {
                var marker = new float2(x, p.Y);
                var markerEnd = new float2(x + Math.Max(1, step), p.Y + 3);
                draw.AddRectFilled(in marker, in markerEnd, Gui.Rgba(.9f,.92f,1));
            }
        }
        float y = end.Y - 88 * 16.667f / ceiling;
        var l = new float2(p.X, y);
        var r = new float2(end.X, y + 1);
        draw.AddRectFilled(in l, in r, Gui.Rgba(1,.84f,.47f));
        ImGui.InvisibleButton("##perf-frame-graph"u8, in size);
        if (ImGui.IsItemHovered())
        {
            int age = PerfSelection.GraphAge(end.X - ImGui.GetMousePos().X, step, n);
            if (age >= 0)
            {
                var f = history[age];
                bool clicked = ImGui.IsItemClicked(ImGuiMouseButton.Left);
                ImGui.SetTooltip($"Кадр #{f.FrameId} · {f.Ms:F2} мс · CPU {TimeText(f.Update + f.Render)} мс · GPU {TimeText(f.Gpu)} мс");
                if (clicked) selection.Select(history, age);
            }
        }
    }

    private void Stats(PerfHistory history, PerfSelection selection, bool fit = false)
    {
        if (history.Count == 0) return;
        var latest = history[0];
        string low = history.Count < 100 ? "…" : history.Low.ToString("F1");
        Gui.Colored(Gui.GoodColor, $"{1000/latest.Ms:F0} FPS   ·   средний {history.Fps:F1}   ·   1%% Low {low}");
        ImGui.Text($"Кадр {latest.Ms:F2} мс   ·   средний {history.Mean:F2}   ·   пик {history.Worst:F2}");
        ImGui.Text($"P95 {history.P95:F2} мс   ·   P99 {history.P99:F2} мс");
        Graph(history, selection, fit);
        Gui.Colored(Gui.Muted, $"Линия 60 FPS (16,67 мс)   ·   выборка {history.Count} кадров · клик по столбцу");
        if (ImGui.Button("Последний"u8)) selection.Latest(history);
        ImGui.SameLine();
        if (ImGui.Button("Худший кадр"u8)) selection.Select(history, history.WorstAge());
        ImGui.SameLine();
        if (ImGui.Button("← старше"u8)) selection.Move(history, 1);
        ImGui.SameLine();
        if (ImGui.Button("новее →"u8)) selection.Move(history, -1);
        int age = selection.ResolveAge(history);
        var f = history[age];
        if (selection.Expired) Gui.Colored(Gui.WarningColor, "Выбранный кадр вышел из истории. Показан последний.");
        ImGui.SeparatorText("Выбранный кадр"u8);
        ImGui.Text($"#{f.FrameId} · эпоха {f.Epoch} · {f.Ms:F3} мс · {(selection.Pinned ? "выбран" : "последний")}");
        ImGui.Text($"CPU обновление {TimeText(f.Update)} мс   ·   отправка графики {TimeText(f.Render)} мс");
        ImGui.Text($"GPU кадра {TimeText(f.Gpu)} мс · среднее {TimeText(history.Gpu)} мс ({history.GpuSamples}/{history.Count})");
        ImGui.Text($"Swap {TimeText(f.Swap)} мс · фоновая пауза {TimeText(f.BackgroundWait)} мс · Box2D {TimeText(f.Physics)} мс (последний шаг)");
        ImGui.Text($"Объекты {NumberText(f.Objects)}   ·   тела {NumberText(f.Bodies)}   ·   спрайты {NumberText(f.Sprites)}");
        ImGui.Text($"Draw calls {NumberText(f.Calls)}   ·   треугольники {NumberText(f.Triangles)}");
        if (f.Geometry is { } g && ImGui.CollapsingHeader("Статистика 3D"u8, ImGuiTreeNodeFlags.DefaultOpen))
        {
            ImGui.Text($"Видно {g.Visible:N0} из {g.Visible + g.Culled:N0}   ·   скрыто {g.Culled:N0}");
            ImGui.Text($"LOD 0   {g.Full:N0}     LOD 1   {g.Lod1:N0}     LOD 2   {g.Lod2:N0}");
            ImGui.Text($"LOD 3   {g.Lod3:N0}     LOD 4   {g.Lod4:N0}");
            ImGui.Text($"Треугольники до LOD   {g.SourceTriangles:N0}   ·   после   {g.DrawnTriangles:N0}");
            ImGui.Text($"Данные экземпляров на GPU   {g.UploadBytes:N0} байт");
            if (g.CacheHit) Gui.Colored(Gui.GoodColor, "Повторно использован буфер статических объектов");
        }
        ImGui.Text($"RAM процесса {(f.Ram/1048576.0)?.ToString("F1") ?? "—"} МБ   ·   GC Alloc игры {NumberText(f.Alloc)} Б");
        ImGui.Text($"VRAM, оценка текстур и буферов кадра {(f.Graphics/1048576.0)?.ToString("F1") ?? "—"} МБ");
        DrawCpuDetail(f, history);
    }

    private void DrawCpuDetail(PerfFrame f, PerfHistory history)
    {
        ImGui.SeparatorText("Детализация CPU · главный поток"u8);
        if (f.Detail is not { } detail)
        {
            Gui.Colored(Gui.Muted, $"Нет детализации выбранного кадра. Записано {history.CpuDetailSamples}/{history.Count}; включите CPU-детализацию для новых кадров.");
            return;
        }
        ImGui.Text($"Измеренные self {detail.TotalExclusiveMs:F3} мс · остаток без меток {TimeText(f.UnattributedWall)} мс");
        ImGui.Text($"GC процесса Gen0/1/2: {detail.Gen0Collections}/{detail.Gen1Collections}/{detail.Gen2Collections} · поток выделил {NumberText(f.DetailAllocated)} Б");
        ImGui.Text($"Физика за кадр: {detail.PhysicsSteps} шагов / {detail.PhysicsMs:F3} мс · поток #{detail.MainThreadId}");
        if (detail.DroppedScopes > 0 || detail.UnclosedScopes > 0)
            Gui.Colored(Gui.WarningColor, $"Лимит меток: пропущено/сведено в Other {detail.DroppedScopes} · незакрыто {detail.UnclosedScopes}");
        Gui.Colored(Gui.Muted, "self = без вложенных областей; incl = вместе с ними. Не складывайте incl. Это elapsed-время потока; GPU и ожидания отдельно.");
        ImGui.Checkbox("Только скрипты/компоненты"u8, ref _onlyScripts);
        ImGui.SameLine();
        ImGui.Checkbox("Все метки"u8, ref _allCpuScopes);
        float2? size = new float2(0, 220);
        if (ImGui.BeginChild("##cpu-scope-list"u8, in size, ImGuiChildFlags.Borders, ImGuiWindowFlags.HorizontalScrollbar))
        {
            int visible = 0;
            foreach (var e in detail.Entries)
            {
                if (_onlyScripts && e.Category is not ("Script" or "Component" or "Game" or "Coroutine" or "Event")) continue;
                if (!_allCpuScopes && visible >= 24) break;
                visible++;
                ImGui.Text($"{e.ExclusiveMs:F3} self · {e.InclusiveMs:F3} incl · {e.Calls}×   {e.Name.Replace("%", "%%")}");
            }
            if (visible == 0) Gui.Colored(Gui.Muted, "Нет меток с выбранным фильтром.");
            else if (!_allCpuScopes && detail.Entries.Count > visible)
                Gui.Colored(Gui.Muted, "Показаны самые дорогие self. Полный список доступен в CSV.");
        }
        ImGui.EndChild();
    }
    private void DrawDiagnostics()
    {
        var size = new float2(610,530);
        if (_profiling)
        {
            ImGui.SetNextWindowSize(in size,ImGuiCond.FirstUseEver);
            if (ImGui.Begin("Профилировщик"u8,ref _profiling))
            {
                ImGui.Checkbox("Заморозить"u8,ref _frozen);
                ImGui.SameLine();
                if (ImGui.Button("Сброс"u8)) ResetProfile();
                ImGui.SameLine();
                if (ImGui.Button("Сохранить CSV"u8) && _history.Count>0) SaveCaptureReport("Frames", _history);
                ImGui.Checkbox("Детализация CPU (скрипты и подсистемы)"u8, ref _cpuDetail);
                if (_frozen && _history.Count > 0)
                {
                    var recorded = _history[0];
                    ImGui.Text($"Заморожено: {recorded.Width}×{recorded.Height} · {recorded.Scope switch { "editor-play" => "Play", "editor-step" => "шаг", _ => "правка" }} · FPS цикла редактора");
                }
                else if (Testing) ImGui.Text("Запись приостановлена на время Stress Test."u8);
                else if (_gameWidth<=0) ImGui.Text("Для записи откройте вкладку «Игра»."u8);
                else ImGui.Text($"Игра {_gameWidth}×{_gameHeight}   ·   {(IsPlaying ? "Play" : "правка")}   ·   FPS цикла редактора");
                Stats(_history, _profileSelection);
                Gui.Colored(Gui.Muted,"Кадр: цикл редактора с ожиданиями. Update/Render и GC Alloc игры — только игра; scopes охватывают главный поток.");
                Gui.Colored(Gui.Muted,"GPU: окно игры; получено / всего кадров. Прочерк — нет замера.");
                if (_report != null) ImGui.Text(_report.Replace("%","%%"));
            }
            ImGui.End();
        }
        if (!_stressOpen) return;
        var testSize = new float2(640,710);
        ImGui.SetNextWindowSize(in testSize,ImGuiCond.FirstUseEver);
        if (ImGui.Begin("Stress Test"u8,ref _stressOpen))
        {
            ImGui.Checkbox("Детализация CPU"u8, ref _cpuDetail);
            if (_cpuDetail) Gui.Colored(Gui.Muted, "CPU: последние 1200 детализированных кадров по завершённым стресс-тестам.");
            if (Testing)
            {
                if (ImGui.Button("Остановить"u8)) StopStress();
                else if (_stress is { } test)
                {
                    ImGui.SameLine();
                    ImGui.Text($"{_runCount-_pendingRuns.Count}/{_runCount} · {StressScene.Labels[test.Kind]} · {test.Width}×{test.Height}");
                    ImGui.Text(test.Warming ? "Прогрев…" : test.SamplingDone ? "Получение последних GPU-замеров…" : $"Замер {test.History.Count}/{StressScene.Samples} · FPS редактора");
                    if (_stressTarget.IsCreated)
                    {
                        float width = Math.Clamp(ImGui.GetContentRegionAvail().X,32,390);
                        var preview = new float2(width,width*9/16);
                        float2? uv0 = new float2(0,1);
                        float2? uv1 = new float2(1,0);
                        ImGui.Image(Gui.Texture(_stressTarget.TextureId),in preview,in uv0,in uv1);
                    }
                    Stats(test.History, _stressSelection);
                }
            }
            else if (_showSummary) DrawStressSummary();
            else
            {
                ImGui.SeparatorText("Нагрузка"u8);
                for (int i=0;i<StressScene.Choices.Length;i++)
                {
                    if (i == StressScene.FirstLod) ImGui.SeparatorText("3D · Сферы с LOD"u8);
                    if (ImGui.Selectable(StressScene.Choices[i],_scenario==i)) _scenario=i;
                }
                ImGui.SeparatorText("Разрешение рендера"u8);
                for (int i=0;i<StressScene.Widths.Length;i++)
                {
                    int w = StressScene.Widths[i];
                    if (ImGui.Selectable($"{w} × {w*9/16}",_resolution==i)) _resolution=i;
                }
                ImGui.Text("20 кадров прогрева, до 180 замеров. VSync временно отключается."u8);
                if (IsPlaying) ImGui.Text("Для запуска остановите игру."u8);
                else
                {
                    int end = StressScene.Labels.Length;
                    if (ImGui.Button("Запустить"u8)) StartStress(_scenario, _scenario+1);
                    ImGui.SameLine();
                    if (ImGui.Button("Сравнить 1 млн"u8)) StartStress(StressScene.ClassicMillion, end);
                    Gui.Tooltip("Два прогона при выбранном разрешении. Сначала обычный LOD, затем адаптивный LOD с кешем.");
                    ImGui.SameLine();
                    if (ImGui.Button("Серия 3D LOD"u8)) StartStress(StressScene.FirstLod, end);
                    if (ImGui.Button("Все сценарии"u8)) StartStress(0, end);
                    ImGui.SameLine();
                    if (ImGui.Button($"Все тесты ({end * StressScene.Widths.Length})")) StartStress(0, end, allSizes: true);
                    Gui.Colored(Gui.Muted,"После прогона здесь откроется отчёт.");
                }
                if (!Testing && _runs.Count > 0 && ImGui.Button("Открыть последний отчёт"u8)) _showSummary = true;
            }
            if (_lastResult.Length>0) ImGui.Text(_lastResult.Replace("%","%%"));
            if (_report != null) ImGui.Text(_report.Replace("%","%%"));
        }
        ImGui.End();
    }

    private void StartStress(int firstKind, int endKind, bool allSizes = false)
    {
        _savedVsync = _app.Window.VSync;
        _app.Window.VSync = false;
        _showSummary = false;
        _runs.Clear();
        _stressSelection.Reset();
        _results.Clear();
        _report = null;
        _lastResult = "";
        _results.Add(StressScene.Header);
        for (int r=0;r<StressScene.Widths.Length;r++)
            if (allSizes || r==_resolution)
                for (int i=firstKind;i<endKind;i++)
                    _pendingRuns.Enqueue((i,r));
        _runCount = _pendingRuns.Count;
    }

    private void RestoreSync()
    {
        if (_savedVsync is bool enabled) _app.Window.VSync = enabled;
        _savedVsync = null;
    }

    private void StopStress()
    {
        RestoreSync();
        _pendingRuns.Clear();
        _stress?.Dispose();
        _stress = null;
        if (_runs.Count > 0)
        {
            _showSummary = true;
            _selectedRun = _runs.MinBy(run => run.History.Fps)!;
            if (!_lastResult.StartsWith("Ошибка")) _lastResult = "";
        }
    }

    private void RunStressFrame()
    {
        if (!Testing)
        {
            // ImGui may still reference the last preview until the next frame.
            if (_stressTarget.IsCreated)
            {
                _stressTarget.Dispose();
                _stressTarget = new();
            }
            return;
        }
        if (!_stressOpen || IsPlaying) { StopStress(); return; }
        try
        {
            if (_stress == null)
            {
                var job = _pendingRuns.Dequeue();
                _stress = new StressScene(job.Kind,job.Resolution);
            }
            _stress.Step(_app.Sprites, _stressTarget, deferCompletion: true);
            FinishStressIfDone();
        }
        catch (Exception ex)
        {
            _lastResult = "Ошибка теста: "+ex.Message;
            EditorLog.Error(_lastResult);
            StopStress();
        }
    }

    private void FinishStressIfDone()
    {
        if (_stress is not { Done: true } test) return;
        var h = test.History;
        h.Summarize();
        string name = StressScene.Labels[test.Kind];
        _runs.Add(new(test.Kind, test.Width, h));
        int excess = _runs.Sum(run => run.History.CpuDetailSamples) - PerfHistory.Capacity;
        if (excess > 0)
            foreach (var run in _runs)
            {
                excess -= run.History.DropOldestCpuDetails(excess);
                if (excess <= 0) break;
            }
        _results.Add(test.Result("editor"));
        _lastResult = $"{name} · {test.Width}×{test.Height} · {h.Fps:F1} FPS · CPU {TimeText(h.Cpu)} мс";
        test.Dispose();
        _stress = null;
        if (_pendingRuns.Count == 0) StopStress();
    }
}
