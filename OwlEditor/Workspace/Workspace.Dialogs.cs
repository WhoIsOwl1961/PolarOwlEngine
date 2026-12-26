using Brutal.ImGuiApi;
using Engine.Scenes;
using Engine.Serialization;
using float2 = Brutal.Numerics.float2;

namespace OwlEditor;

internal sealed partial class Workspace
{
    private readonly GameBuilder _builder = new();
    private readonly ImInputString _savePath = new(256);
    private readonly ImInputString _prefabPath = new(256);
    private readonly ImInputString _nameInput = new(256);
    private readonly ImInputString _buildPath = new(512);
    private bool _openSaveAs;
    private bool _openSavePrefab;
    private bool _openName;
    private bool _openDelete;
    private bool _openBuild;
    private bool _buildZip = true;
    private bool _keepPreviousBuild = true;
    private bool _buildOpenFolder = true;
    private GameObject? _prefabSource;
    private string _nameTitle = "";
    private Action<string>? _nameAction;
    private string? _deletePath;

    // Настройки проекта (окно).
    private bool _showProjectSettings;
    private readonly ImInputString _settingName = new(128);
    private readonly ImInputString _settingCompany = new(128);
    private readonly ImInputString _settingVersion = new(32);
    private readonly ImInputString _settingStudio = new(128);
    private bool _settingsLoaded;

    private void OpenSaveAs() => _openSaveAs = true;

    private void OpenSavePrefab(GameObject gameObject)
    {
        _prefabSource = gameObject;
        _openSavePrefab = true;
    }

    private void OpenBuildDialog() => _openBuild = true;

    /* Спросить имя (новая папка, скрипт, переименование). */
    private void AskName(string title, string initial, Action<string> action)
    {
        _nameTitle = title;
        _nameInput.SetValue(initial.AsSpan());
        _nameAction = action;
        _openName = true;
    }

    private void AskDelete(string path)
    {
        _deletePath = path;
        _openDelete = true;
    }

    private void RunStandalone()
    {
        if (_scripts.IsBuilding)
        {
            EditorLog.Warning("Подожди, пока скомпилируются скрипты.");
            return;
        }
        if (IsDirty && ScenePath is not null && !IsPlaying)
            SaveScene(); // отдельная игра берёт сцены из файлов
        _builder.RunStandalone(ProjectDir, CsprojPath, AssemblyName);
    }

    private void DrawDialogs()
    {
        if (_openConfirm)
        {
            _openConfirm = false;
            ImGui.OpenPopup("Сохранить изменения?"u8);
        }
        if (_openSaveAs)
        {
            _openSaveAs = false;
            _savePath.SetValue((ScenePath ?? "Scenes/Новая.scene").AsSpan());
            ImGui.OpenPopup("Сохранить сцену"u8);
        }
        if (_openSavePrefab && _prefabSource is { } source)
        {
            _openSavePrefab = false;
            _prefabPath.SetValue($"Prefabs/{SafeFileName(source.Name)}.prefab".AsSpan());
            ImGui.OpenPopup("Сохранить префаб"u8);
        }
        if (_openName)
        {
            _openName = false;
            ImGui.OpenPopup("Имя"u8);
        }
        if (_openDelete)
        {
            _openDelete = false;
            ImGui.OpenPopup("Удалить?"u8);
        }
        if (_openBuild)
        {
            _openBuild = false;
            if (_buildPath.ToString().Trim().Length == 0)
                _buildPath.SetValue(Path.Combine(ProjectDir, "Build", AssemblyName).AsSpan());
            ImGui.OpenPopup("Собрать игру"u8);
        }

        DrawConfirmPopup();
        DrawSaveScenePopup();
        DrawSavePrefabPopup();
        DrawNamePopup();
        DrawDeletePopup();
        DrawBuildPopup();
        DrawScriptHelp();
    }

    private bool _openScriptHelp;
    private string[]? _scriptHelp;

    private void DrawScriptHelp()
    {
        if (_openScriptHelp)
        {
            _openScriptHelp = false;
            ImGui.OpenPopup("Справка по игровому API"u8);
        }
        CenterNextWindow();
        var area = ImGui.GetMainViewport().WorkSize;
        var size = new float2(MathF.Min(720f, area.X * .92f), MathF.Min(600f, area.Y * .9f));
        ImGui.SetNextWindowSize(in size, ImGuiCond.Appearing);
        if (!ImGui.BeginPopupModal("Справка по игровому API"u8, ImGuiWindowFlags.None)) return;
        if (_scriptHelp == null)
        {
            using var stream = typeof(Workspace).Assembly.GetManifestResourceStream("OwlEditor.Scripting.md");
            using var reader = new StreamReader(stream!);
            _scriptHelp = reader.ReadToEnd().ReplaceLineEndings("\n").Split('\n');
        }
        Gui.Colored(Gui.Muted, $"Язык проекта – {Language.Name}");
        float2? body = new float2(0, -42f);
        if (ImGui.BeginChild("##script-help"u8, in body, ImGuiChildFlags.Borders, ImGuiWindowFlags.None))
        {
            ImGui.PushTextWrapPos(ImGui.GetCursorPosX() + ImGui.GetContentRegionAvail().X);
            foreach (string line in _scriptHelp)
            {
                if (line.Length == 0) Gui.VSpace(4f);
                else if (line.StartsWith('#')) Gui.Colored(Gui.Muted, line.TrimStart('#', ' '));
                else ImGui.Text(line);
            }
            ImGui.PopTextWrapPos();
        }
        ImGui.EndChild();
        if (Gui.AccentButton("Закрыть", 124f)) ImGui.CloseCurrentPopup();
        ImGui.EndPopup();
    }

    private static void CenterNextWindow()
    {
        var viewport = ImGui.GetMainViewport();
        var center = new float2(viewport.WorkPos.X + viewport.WorkSize.X / 2f, viewport.WorkPos.Y + viewport.WorkSize.Y / 2f);
        float2? pivot = new float2(0.5f, 0.5f);
        ImGui.SetNextWindowPos(in center, ImGuiCond.Appearing, in pivot);
    }

    private void DrawConfirmPopup()
    {
        CenterNextWindow();
        if (!ImGui.BeginPopupModal("Сохранить изменения?"u8, ImGuiWindowFlags.AlwaysAutoResize))
            return;
        ImGui.Text($"В сцене «{ScenePath ?? "новая сцена"}» есть несохранённые изменения.");
        Gui.VSpace(6f);
        if (Gui.AccentButton("Сохранить", 140f))
        {
            var action = _afterConfirm;
            _afterConfirm = null;
            ImGui.CloseCurrentPopup();
            if (ScenePath is null)
            {
                OpenSaveAs(); // новую сцену сначала назовём; действие — в следующий раз
            }
            else
            {
                SaveScene();
                if (action is not null)
                    Defer(action);
            }
        }
        ImGui.SameLine();
        if (Gui.Button("Не сохранять", 140f))
        {
            var action = _afterConfirm;
            _afterConfirm = null;
            _savedJson = _baseline; // изменения выбрасываем осознанно
            ImGui.CloseCurrentPopup();
            if (action is not null)
                Defer(action);
        }
        ImGui.SameLine();
        if (Gui.Button("Отмена", 100f))
        {
            _afterConfirm = null;
            ImGui.CloseCurrentPopup();
        }
        ImGui.EndPopup();
    }

    private void DrawSaveScenePopup()
    {
        CenterNextWindow();
        if (!ImGui.BeginPopupModal("Сохранить сцену"u8, ImGuiWindowFlags.AlwaysAutoResize))
            return;
        ImGui.Text("Путь внутри папки Assets:"u8);
        ImGui.SetNextItemWidth(420f);
        if (ImGui.IsWindowAppearing())
            ImGui.SetKeyboardFocusHere();
        bool enter = ImGui.InputText("##scene-path"u8, _savePath, ImGuiInputTextFlags.EnterReturnsTrue);
        if (Gui.AccentButton("Сохранить", 140f) || enter)
        {
            string path = _savePath.ToString();
            Defer(() => SaveSceneAs(path));
            ImGui.CloseCurrentPopup();
        }
        ImGui.SameLine();
        if (Gui.Button("Отмена", 100f))
            ImGui.CloseCurrentPopup();
        ImGui.EndPopup();
    }

    private void DrawSavePrefabPopup()
    {
        CenterNextWindow();
        if (!ImGui.BeginPopupModal("Сохранить префаб"u8, ImGuiWindowFlags.AlwaysAutoResize))
            return;
        ImGui.Text("Путь внутри папки Assets:"u8);
        ImGui.SetNextItemWidth(420f);
        bool enter = ImGui.InputText("##prefab-path"u8, _prefabPath, ImGuiInputTextFlags.EnterReturnsTrue);
        Gui.Colored(Gui.Muted, "Префаб — заготовка объекта: перетащи его из окна «Проект» в сцену, сколько нужно раз.");
        if ((Gui.AccentButton("Сохранить", 140f) || enter) && _prefabSource is { IsDestroyed: false } source)
        {
            string relative = NormalizeAssetPath(_prefabPath.ToString(), ".prefab");
            try
            {
                Prefab.Save(source, Path.Combine(AssetsDir, relative));
                RefreshBrowser();
                EditorLog.Info($"Префаб сохранён: {relative}. В коде: Instantiate(Content.LoadPrefab(\"{relative}\"), позиция)");
            }
            catch (Exception exception)
            {
                EditorLog.Error("Не удалось сохранить префаб: " + exception.Message);
            }
            ImGui.CloseCurrentPopup();
        }
        ImGui.SameLine();
        if (Gui.Button("Отмена", 100f))
            ImGui.CloseCurrentPopup();
        ImGui.EndPopup();
    }

    private void DrawNamePopup()
    {
        CenterNextWindow();
        if (!ImGui.BeginPopupModal("Имя"u8, ImGuiWindowFlags.AlwaysAutoResize))
            return;
        ImGui.Text(_nameTitle);
        ImGui.SetNextItemWidth(360f);
        if (ImGui.IsWindowAppearing())
            ImGui.SetKeyboardFocusHere();
        bool enter = ImGui.InputText("##name-input"u8, _nameInput, ImGuiInputTextFlags.EnterReturnsTrue | ImGuiInputTextFlags.AutoSelectAll);
        if (Gui.AccentButton("OK", 120f) || enter)
        {
            string value = _nameInput.ToString().Trim();
            var action = _nameAction;
            _nameAction = null;
            if (value.Length > 0 && action is not null)
                Defer(() => action(value));
            ImGui.CloseCurrentPopup();
        }
        ImGui.SameLine();
        if (Gui.Button("Отмена", 100f))
        {
            _nameAction = null;
            ImGui.CloseCurrentPopup();
        }
        ImGui.EndPopup();
    }

    private void DrawDeletePopup()
    {
        CenterNextWindow();
        if (!ImGui.BeginPopupModal("Удалить?"u8, ImGuiWindowFlags.AlwaysAutoResize))
            return;
        string path = _deletePath ?? "";
        bool folder = Directory.Exists(path);
        ImGui.Text(folder ? $"Удалить папку «{Path.GetFileName(path)}» со всем содержимым?" : $"Удалить «{Path.GetFileName(path)}»?");
        Gui.Colored(Gui.ErrorColor, "Файлы удаляются насовсем, не в Корзину.");
        Gui.VSpace(4f);
        if (Gui.Button("Удалить", 120f))
        {
            string target = path;
            Defer(() => DeleteAsset(target));
            _deletePath = null;
            ImGui.CloseCurrentPopup();
        }
        ImGui.SameLine();
        if (Gui.AccentButton("Отмена", 120f))
        {
            _deletePath = null;
            ImGui.CloseCurrentPopup();
        }
        ImGui.EndPopup();
    }

    private void DrawBuildPopup()
    {
        CenterNextWindow();
        if (!ImGui.BeginPopupModal("Собрать игру"u8, ImGuiWindowFlags.AlwaysAutoResize))
            return;
        ImGui.Text($"«{Project.Name}» для Windows (x64). .NET входит в сборку.");
        if (Language.PlayerRuntime is { } runtime)
            ImGui.Text($"Для работы скриптов на компьютере игрока потребуется {runtime}.");
        Gui.VSpace(4f);
        ImGui.Text("Папка сборки:"u8);
        ImGui.SetNextItemWidth(460f);
        ImGui.InputText("##build-path"u8, _buildPath);
        ImGui.SameLine();
        if (Gui.Button("Обзор…", 90f))
        {
            string? picked = NativeDialogs.PickFolder("Куда собрать игру", ProjectDir, 0);
            if (picked is not null)
                _buildPath.SetValue(Path.Combine(picked, AssemblyName).AsSpan());
        }
        ImGui.Checkbox("Упаковать в zip для раздачи"u8, ref _buildZip);
        ImGui.Checkbox("Сохранять предыдущую сборку"u8, ref _keepPreviousBuild);
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.DelayNormal))
            ImGui.SetTooltip("Копия остаётся при замене старого экспорта NightOwl. При сбое откат сработает в любом случае."u8);
        ImGui.Checkbox("Открыть папку после сборки"u8, ref _buildOpenFolder);
        if (IsDirty)
            Gui.Colored(Gui.WarningColor, "Открытая сцена изменена — она будет сохранена перед сборкой.");
        if (!File.Exists(Path.Combine(AssetsDir, Project.StartScene)))
            Gui.Colored(Gui.ErrorColor, $"Стартовой сцены «{Project.StartScene}» нет. Укажи её в «Настройках проекта».");
        Gui.Colored(Gui.Muted, "Первая сборка — около минуты. Ход сборки — в «Консоли».");
        Gui.VSpace(4f);
        if (Gui.AccentButton("Собрать", 140f))
        {
            string output = _buildPath.ToString().Trim();
            if (!Path.IsPathFullyQualified(output))
                output = Path.Combine(ProjectDir, output);
            if (IsDirty && ScenePath is not null && !IsPlaying)
                SaveScene();
            _builder.Publish(ProjectDir, CsprojPath, AssemblyName, output, _buildZip, _buildOpenFolder, keepPreviousBuild: _keepPreviousBuild);
            ImGui.CloseCurrentPopup();
        }
        ImGui.SameLine();
        if (Gui.Button("Отмена", 100f))
            ImGui.CloseCurrentPopup();
        ImGui.EndPopup();
    }

    // ---------- Настройки проекта ----------

    private void DrawProjectSettings()
    {
        if (!_showProjectSettings)
        {
            _settingsLoaded = false;
            return;
        }
        if (!_settingsLoaded)
        {
            _settingName.SetValue(Project.Name.AsSpan());
            _settingCompany.SetValue(Project.Company.AsSpan());
            _settingVersion.SetValue(Project.Version.AsSpan());
            _settingStudio.SetValue((Project.StudioName ?? "").AsSpan());
            _settingsLoaded = true;
            ImGui.SetWindowFocus("Настройки проекта"u8);
        }
        if (!ImGui.Begin("Настройки проекта"u8, ref _showProjectSettings))
        {
            ImGui.End();
            return;
        }

        bool changed = false;
        bool resolutionChanged = false;
        ImGui.SeparatorText("Игра"u8);
        if (ImGui.InputText("Название"u8, _settingName))
        {
            Project.Name = _settingName.ToString().Trim();
            changed = true;
        }
        if (ImGui.InputText("Студия / автор"u8, _settingCompany))
        {
            Project.Company = _settingCompany.ToString().Trim();
            changed = true;
        }
        if (ImGui.InputText("Версия"u8, _settingVersion))
        {
            Project.Version = _settingVersion.ToString().Trim();
            changed = true;
        }

        if (ImGui.BeginCombo("Стартовая сцена"u8, Project.StartScene))
        {
            foreach (string file in GetAllAssetFiles())
            {
                if (!file.EndsWith(".scene", StringComparison.OrdinalIgnoreCase))
                    continue;
                if (ImGui.Selectable(file, file == Project.StartScene))
                {
                    Project.StartScene = file;
                    changed = true;
                }
            }
            ImGui.EndCombo();
        }

        ImGui.SeparatorText("Экран"u8);
        int width = Project.Width;
        int height = Project.Height;
        if (ImGui.InputInt("Ширина"u8, ref width, 16, 160))
        {
            Project.Width = Math.Clamp(width, 16, 8192);
            changed = resolutionChanged = true;
        }
        if (ImGui.InputInt("Высота"u8, ref height, 16, 160))
        {
            Project.Height = Math.Clamp(height, 16, 8192);
            changed = resolutionChanged = true;
        }
        Gui.Colored(Gui.Muted, "Виртуальное разрешение: игра рисуется в нём и вписывается в окно любого размера.");
        bool pixelArt = Project.PixelArt;
        if (ImGui.Checkbox("Пиксель-арт (масштаб только целый: ×2, ×3…)"u8, ref pixelArt))
        {
            Project.PixelArt = pixelArt;
            changed = resolutionChanged = true;
        }
        bool fullscreen = Project.Fullscreen;
        if (ImGui.Checkbox("Запускаться во весь экран"u8, ref fullscreen))
        {
            Project.Fullscreen = fullscreen;
            changed = true;
        }
        bool resizable = Project.Resizable;
        if (ImGui.Checkbox("Окно можно растягивать"u8, ref resizable))
        {
            Project.Resizable = resizable;
            changed = true;
        }
        bool vsync = Project.VSync;
        if (ImGui.Checkbox("Вертикальная синхронизация (VSync)"u8, ref vsync))
        {
            Project.VSync = vsync;
            changed = true;
        }
        int maxFps = Project.MaxFps;
        if (ImGui.InputInt("Предел FPS (0 — нет)"u8, ref maxFps, 10, 30))
        {
            Project.MaxFps = Math.Clamp(maxFps, 0, 1000);
            changed = true;
        }

        ImGui.SeparatorText("Заставки и значок"u8);
        Gui.Colored(Gui.Muted, "Логотип BRUTAL показывается при запуске всегда (лицензия BRUTAL, п. 2.2).");
        bool splash = Project.ShowSplash;
        if (ImGui.Checkbox("Заставка студии после BRUTAL"u8, ref splash))
        {
            Project.ShowSplash = splash;
            changed = true;
        }
        if (ImGui.InputText("Студия на заставке"u8, _settingStudio))
        {
            string studio = _settingStudio.ToString().Trim();
            Project.StudioName = studio.Length == 0 ? null : studio;
            changed = true;
        }
        changed |= PngCombo("Логотип студии", Project.StudioLogo, value => Project.StudioLogo = value);
        changed |= PngCombo("Значок окна", Project.Icon, value => Project.Icon = value);
        Gui.Colored(Gui.Muted, "Значок .exe — файл icon.ico в папке проекта.");

        if (changed)
            SaveProjectSettings();
        if (resolutionChanged)
            Defer(RecreateEditGame);
        ImGui.End();
    }

    private bool PngCombo(string label, string? current, Action<string?> set)
    {
        bool changed = false;
        if (ImGui.BeginCombo(label, current ?? "(нет)"))
        {
            if (ImGui.Selectable("(нет)"u8, current is null))
            {
                set(null);
                changed = true;
            }
            foreach (string file in GetAllAssetFiles())
            {
                if (!file.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
                    continue;
                if (ImGui.Selectable(file, file == current))
                {
                    set(file);
                    changed = true;
                }
            }
            ImGui.EndCombo();
        }
        return changed;
    }
}
