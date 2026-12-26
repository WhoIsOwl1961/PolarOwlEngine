using Brutal.ImGuiApi;
using float2 = Brutal.Numerics.float2;

namespace OwlEditor;

internal sealed partial class Workspace
{
    private bool _layoutChecked;
    private bool _resetLayout;

    /* Окна пристыкованы к краям главного окна. Первый запуск — раскладка как в Unity. */
    private void DrawDockSpace()
    {
        var viewport = ImGui.GetMainViewport();
        ImGuiID id = ImGui.GetID("OwlDockSpace"u8);
        if (!_layoutChecked || _resetLayout)
        {
            var node = ImGui.Internal.DockBuilderGetNode(id);
            if (_resetLayout || node.IsNull() || !Brutal.ImGuiApi.Internal.ImGuiDockNodeExtensions.IsSplitNode(node))
                BuildDefaultLayout(id, viewport.WorkSize);
            _layoutChecked = true;
            _resetLayout = false;
        }
        ImGui.DockSpaceOverViewport(id, viewport, ImGuiDockNodeFlags.None);
    }

    private static void BuildDefaultLayout(ImGuiID id, float2 size)
    {
        ImGui.Internal.DockBuilderRemoveNode(id);
        ImGui.Internal.DockBuilderAddNode(id, (ImGuiDockNodeFlags)1024); // флаг «это док-пространство»
        ImGui.Internal.DockBuilderSetNodeSize(id, size);

        ImGuiID main = id;
        ImGui.Internal.DockBuilderSplitNode(main, ImGuiDir.Left, 0.17f, out ImGuiID left, out main);
        ImGui.Internal.DockBuilderSplitNode(main, ImGuiDir.Right, 0.26f, out ImGuiID right, out main);
        ImGui.Internal.DockBuilderSplitNode(main, ImGuiDir.Down, 0.30f, out ImGuiID bottom, out main);

        ImGui.Internal.DockBuilderDockWindow("Иерархия"u8, left);
        ImGui.Internal.DockBuilderDockWindow("Инспектор"u8, right);
        ImGui.Internal.DockBuilderDockWindow("Настройки проекта"u8, right);
        ImGui.Internal.DockBuilderDockWindow("Проект"u8, bottom);
        ImGui.Internal.DockBuilderDockWindow("Консоль"u8, bottom);
        ImGui.Internal.DockBuilderDockWindow("Игра"u8, main);
        ImGui.Internal.DockBuilderDockWindow("Сцена"u8, main);
        ImGui.Internal.DockBuilderFinish(id);
    }

    private bool IsMobileProject => Project.Template is "android-app" or "android-game";

    private void BuildCurrentTarget()
    {
        if (!IsMobileProject) { OpenBuildDialog(); return; }
        if (IsPlaying) { EditorLog.Warning("Останови Play перед сборкой APK."); return; }
        CommitUndo();
        if (IsDirty) { EditorLog.Warning("Сохрани сцену перед сборкой APK (Ctrl+S)."); return; }
        _builder.BuildAndroid(ProjectDir);
    }

    private void DrawMainMenu()
    {
        if (!ImGui.BeginMainMenuBar())
            return;

        if (ImGui.BeginMenu("Файл"u8))
        {
            if (ImGui.MenuItem("Новая сцена"u8, "Ctrl+N"u8, false, !IsPlaying))
                Defer(NewScene);
            if (ImGui.BeginMenu("Открыть сцену"u8, !IsPlaying))
            {
                bool any = false;
                foreach (string file in GetAllAssetFiles())
                {
                    if (!file.EndsWith(".scene", StringComparison.OrdinalIgnoreCase))
                        continue;
                    any = true;
                    if (ImGui.MenuItem(file, ""u8, file == ScenePath))
                    {
                        string path = file;
                        Defer(() => OpenScene(path));
                    }
                }
                if (!any)
                    Gui.Colored(Gui.Muted, "Сцен пока нет");
                ImGui.EndMenu();
            }
            ImGui.Separator();
            if (ImGui.MenuItem("Сохранить сцену"u8, "Ctrl+S"u8, false, !IsPlaying))
                Defer(SaveScene);
            if (ImGui.MenuItem("Сохранить сцену как…"u8, ""u8, false, !IsPlaying))
                OpenSaveAs();
            if (ImGui.MenuItem("Восстановить автосохранение"u8, ""u8, false, !IsPlaying))
                Defer(() => Recover(SnapshotPath));
            if (ScenePath is { } current && ImGui.MenuItem("Открыть предыдущую версию"u8, ""u8, false, !IsPlaying))
                Defer(() => Recover(Path.Combine(AssetsDir, current) + ".bak"));
            if (ImGui.MenuItem("Профайлер окна игры"u8, ""u8, _profiling))
                _profiling = !_profiling;
            ImGui.Separator();
            if (ImGui.MenuItem("Закрыть проект"u8))
                Defer(() => ConfirmDiscard(_app.CloseProject));
            if (ImGui.MenuItem("Выход"u8, "Alt+F4"u8))
                Defer(() => ConfirmDiscard(_app.Quit));
            ImGui.EndMenu();
        }

        if (ImGui.BeginMenu("Правка"u8))
        {
            if (ImGui.MenuItem("Отменить"u8, "Ctrl+Z"u8, false, CanUndo))
                Defer(Undo);
            if (ImGui.MenuItem("Повторить"u8, "Ctrl+Y"u8, false, CanRedo))
                Defer(Redo);
            ImGui.Separator();
            if (Selected is { } selected)
                DrawObjectMenu(selected);
            else
                Gui.Colored(Gui.Muted, "Объект не выбран");
            ImGui.EndMenu();
        }

        if (ImGui.BeginMenu("Объект"u8))
        {
            DrawCreateMenu();
            ImGui.EndMenu();
        }

        if (ImGui.BeginMenu("Скрипты"u8))
        {
            if (ImGui.MenuItem("Новый скрипт…"u8))
                AskName("Новый скрипт (имя класса, латиницей)", "MyComponent", name => CreateScript(name.Trim(), open: true));
            if (ImGui.MenuItem("Пересобрать"u8, "Ctrl+R"u8, false, !_scripts.IsBuilding))
                Defer(RebuildScripts);
            ImGui.Separator();
            if (ImGui.MenuItem("Открыть проект в Visual Studio"u8))
                OpenInVisualStudio();
            if (!IsMobileProject && ImGui.MenuItem("Справка по игровому API"u8))
                _openScriptHelp = true;
            if (ImGui.MenuItem("Открыть папку Scripts"u8))
                Shell.Open(ScriptsDir);
            ImGui.EndMenu();
        }

        if (ImGui.BeginMenu("Проект"u8))
        {
            if (ImGui.MenuItem("Настройки проекта…"u8))
                _showProjectSettings = true;
            if (IsMobileProject)
            {
                if (ImGui.MenuItem("Собрать APK (Debug)"u8, "Ctrl+B"u8, false, !_builder.IsBusy && !IsPlaying))
                    BuildCurrentTarget();
                if (ImGui.MenuItem("Папка Android"u8)) Shell.Open(Path.Combine(ProjectDir,"Android"));
                if (ImGui.MenuItem("Собрать для Windows…"u8, ""u8, false, !_builder.IsBusy))
                    OpenBuildDialog();
            }
            else if (ImGui.MenuItem("Собрать игру…"u8, "Ctrl+B"u8, false, !_builder.IsBusy))
                OpenBuildDialog();
            if (ImGui.MenuItem("Запустить игру отдельным окном"u8, ""u8, false, !_builder.IsBusy))
                Defer(RunStandalone);
            ImGui.Separator();
            if (ImGui.MenuItem("Открыть папку проекта"u8))
                Shell.Open(ProjectDir);
            ImGui.EndMenu();
        }

        if (ImGui.BeginMenu("Окна"u8))
        {
            if (ImGui.MenuItem("Профилировщик"u8, ""u8, _profiling))
                _profiling = !_profiling;
            if (ImGui.MenuItem("Stress Test"u8, ""u8, _stressOpen))
                _stressOpen = !_stressOpen;
            ImGui.Separator();
            if (ImGui.MenuItem("Сбросить раскладку окон"u8))
                _resetLayout = true;
            if (ImGui.MenuItem("Сцена"u8))
                _focusSceneView = true;
            if (ImGui.MenuItem("Игра"u8))
                _focusGameView = true;
            ImGui.EndMenu();
        }

        ImGui.EndMainMenuBar();
        DrawEditorToolbar();
    }

    /* Горячие клавиши редактора (когда не печатаем в поле и не играем в окне «Игра»). */
    private void HandleHotkeys()
    {
        var io = ImGui.GetIO();
        bool ctrl = io.KeyCtrl;
        bool shift = io.KeyShift;

        // Управление игрой — всегда, даже когда фокус у игры.
        if (ctrl && ImGui.IsKeyPressed(ImGuiKey.P, false))
        {
            if (shift)
                Defer(TogglePause);
            else if (IsPlaying)
                Defer(Stop);
            else
                Defer(Play);
            return;
        }
        if (_gameViewFocused || io.WantTextInput)
            return;

        if (ctrl && ImGui.IsKeyPressed(ImGuiKey.S, false))
            Defer(SaveScene);
        if (ctrl && ImGui.IsKeyPressed(ImGuiKey.R, false))
            Defer(RebuildScripts);
        if (ctrl && ImGui.IsKeyPressed(ImGuiKey.B, false) && !_builder.IsBusy)
            BuildCurrentTarget();
        if (ctrl && ImGui.IsKeyPressed(ImGuiKey.N, false) && !IsPlaying)
            Defer(NewScene);
        if (ctrl && ImGui.IsKeyPressed(ImGuiKey.Z, false))
            Defer(shift ? Redo : Undo);
        if (ctrl && ImGui.IsKeyPressed(ImGuiKey.Y, false))
            Defer(Redo);
        if (ctrl && ImGui.IsKeyPressed(ImGuiKey.V, false))
            PasteObject();

        // Инструменты окна «Сцена» (как в Unity): W — двигать, E — крутить.
        if (!_mode3D && !ctrl && ImGui.IsKeyPressed(ImGuiKey.W, false))
            _rotateTool = false;
        if (!_mode3D && !ctrl && ImGui.IsKeyPressed(ImGuiKey.E, false))
            _rotateTool = true;

        if (Selected is { } selected)
        {
            if (ImGui.IsKeyPressed(ImGuiKey.Delete, false))
                DeleteObject(selected);
            if (ctrl && ImGui.IsKeyPressed(ImGuiKey.D, false))
                DuplicateObject(selected);
            if (ctrl && ImGui.IsKeyPressed(ImGuiKey.C, false))
                CopyObject(selected);
            if (!ctrl && ImGui.IsKeyPressed(ImGuiKey.F, false))
                FocusOnSelected();
            if (ImGui.IsKeyPressed(ImGuiKey.Escape, false))
                Selected = null;
        }
        else if (_browserSelected is { } file && ImGui.IsKeyPressed(ImGuiKey.Delete, false))
        {
            AskDelete(file);
        }
    }

    private void OpenInVisualStudio()
    {
        string? solution = Directory.EnumerateFiles(ProjectDir, "*.sln").FirstOrDefault()
            ?? Directory.EnumerateFiles(ProjectDir, "*.slnx").FirstOrDefault();
        Shell.Open(solution ?? CsprojPath);
    }
}
