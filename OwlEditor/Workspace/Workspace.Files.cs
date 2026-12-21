using System.Numerics;
using Brutal.ImGuiApi;
using Engine.Graphics;
using Engine;
using Engine.Scenes;
using Engine.Serialization;
using float2 = Brutal.Numerics.float2;
using float4 = Brutal.Numerics.float4;

namespace OwlEditor;

internal sealed partial class Workspace
{
    private const float TileSize = 84f;
    private static readonly string[] ImageExtensions = [".png", ".jpg", ".jpeg", ".bmp", ".tga"];

    private readonly ImInputString _browserFilter = new(64);
    private readonly Dictionary<string, (DateTime Stamp, Texture? Texture)> _thumbnails = new(StringComparer.OrdinalIgnoreCase);
    private string _browserFolder = "";
    private string? _browserSelected;
    private string? _draggedAsset;
    private readonly BrowserDirectoryCache _browserDirectories = new();
    private readonly Dictionary<string, string> _browserLabels = new(StringComparer.Ordinal);
    private float _browserLabelFontSize;
    private string[] _allAssetFiles = [];
    private double _allAssetsAt = double.NegativeInfinity;

    private void DrawProjectBrowser()
    {
        if (!ImGui.Begin("Проект"u8))
        {
            ImGui.End();
            return;
        }

        // Сначала запрос текущей папки: при раскрытом дереве она не ждёт других узлов.
        var entries = GetBrowserEntries();
        // Слева — папки, справа — содержимое.
        float2? treeSize = new float2(220f, 0f);
        if (ImGui.BeginChild("##folders"u8, in treeSize, ImGuiChildFlags.Borders | ImGuiChildFlags.ResizeX, ImGuiWindowFlags.None))
        {
            using var treeScope = CpuProfiler.Scope("Editor.UI.ProjectBrowser.Tree");
            DrawFolderNode(AssetsDir, "Assets");
            DrawFolderNode(ScriptsDir, "Scripts");
        }
        ImGui.EndChild();
        ImGui.SameLine();

        float2? listSize = new float2(0f, 0f);
        if (ImGui.BeginChild("##files"u8, in listSize, ImGuiChildFlags.None, ImGuiWindowFlags.None))
        {
            using (CpuProfiler.Scope("Editor.UI.ProjectBrowser.Toolbar")) DrawBrowserToolbar();
            ImGui.Separator();
            // При переходе кнопкой наверх снимок текущей папки мог измениться.
            entries = GetBrowserEntries();
            using (CpuProfiler.Scope("Editor.UI.ProjectBrowser.Tiles")) DrawBrowserTiles(entries);
        }
        ImGui.EndChild();
        ImGui.End();
    }

    private void DrawFolderNode(string path, string label)
    {
        var snapshot = _browserDirectories.Get(path);
        if (snapshot is { Exists: false }) return;
        var children = snapshot?.Folders;
        var flags = ImGuiTreeNodeFlags.OpenOnArrow | ImGuiTreeNodeFlags.SpanAvailWidth;
        if (children is { Length: 0 })
            flags |= ImGuiTreeNodeFlags.Leaf;
        if (string.Equals(path, _browserFolder, StringComparison.OrdinalIgnoreCase))
            flags |= ImGuiTreeNodeFlags.Selected;
        if (_browserFolder.StartsWith(path, StringComparison.OrdinalIgnoreCase))
            ImGui.SetNextItemOpen(true, ImGuiCond.Once);

        bool open = ImGui.TreeNodeEx(path, flags, label);
        if (ImGui.IsItemClicked() && !ImGui.IsItemToggledOpen())
            SetBrowserFolder(path);
        if (ImGui.BeginDragDropTarget())
        {
            if (!ImGui.AcceptDragDropPayload("OWL_ASSET"u8).IsNull() && _draggedAsset is { } dragged)
                Defer(() => MoveAsset(dragged, path));
            ImGui.EndDragDropTarget();
        }
        if (open)
        {
            if (children is not null)
                foreach (var child in children)
                    DrawFolderNode(child.Path, child.Name);
            ImGui.TreePop();
        }
    }

    private void DrawBrowserToolbar()
    {
        if (ImGui.Button("↑"u8) && !IsRoot(_browserFolder))
            SetBrowserFolder(Path.GetDirectoryName(_browserFolder)!);
        Gui.Tooltip("Папка выше");
        ImGui.SameLine();
        ImGui.AlignTextToFramePadding();
        Gui.Colored(Gui.Muted, Path.GetRelativePath(ProjectDir, _browserFolder).Replace('\\', '/'));
        ImGui.SameLine();
        if (ImGui.Button("Импорт…"u8))
        {
            string? file = NativeDialogs.PickFile("Добавить файл в проект", null, 0, "Картинки, звуки, шрифты", "*.png;*.jpg;*.jpeg;*.bmp;*.tga;*.wav;*.json;*.ttf");
            if (file is not null)
                ImportFiles([file]);
        }
        Gui.Tooltip("Или просто перетащи файлы из Проводника в окно редактора.");
        ImGui.SameLine();
        if (ImGui.Button("Создать…"u8))
            ImGui.OpenPopup("browser-create"u8);
        if (ImGui.BeginPopup("browser-create"u8))
        {
            DrawBrowserCreateMenu();
            ImGui.EndPopup();
        }
        ImGui.SameLine();
        ImGui.SetNextItemWidth(MathF.Max(80f, ImGui.GetContentRegionAvail().X));
        ImGui.InputTextWithHint("##browser-filter"u8, "поиск"u8, _browserFilter);
    }

    private void DrawBrowserCreateMenu()
    {
        if (ImGui.MenuItem("Папку"u8))
            AskName("Новая папка", "Новая папка", name =>
            {
                Directory.CreateDirectory(Path.Combine(_browserFolder, SafeFileName(name)));
                RefreshBrowser();
            });
        if (ImGui.MenuItem("Сцену"u8))
            AskName("Новая сцена", "Уровень", name =>
            {
                string relative = NormalizeAssetPath(Path.Combine(ToAssetFolder(_browserFolder), SafeFileName(name)), ".scene");
                string full = Path.Combine(AssetsDir, relative);
                if (File.Exists(full))
                {
                    EditorLog.Warning("Такая сцена уже есть: " + relative);
                    return;
                }
                SceneSerializer.WriteFile(full, "{\n  \"format\": 1,\n  \"type\": \"scene\",\n  \"objects\": []\n}\n");
                RefreshBrowser();
                OpenScene(relative);
            });
        if (ImGui.MenuItem("Скрипт…"u8))
            AskName("Новый скрипт (имя класса, латиницей)", "MyComponent", name =>
            {
                string folder = IsInside(_browserFolder, ScriptsDir) ? _browserFolder : ScriptsDir;
                CreateScript(name.Trim(), open: true, folder);
            });
    }

    private void DrawBrowserTiles(BrowserDirectoryCache.Snapshot? snapshot)
    {
        var entries = snapshot?.Entries ?? [];
        // При смене размера шрифта подписи пересчитываются; во всех остальных кадрах
        // не тратим вызовы ImGui.CalcTextSize на одни и те же имена файлов.
        float fontSize = ImGui.GetFontSize();
        if (fontSize != _browserLabelFontSize || _browserLabels.Count > 8192)
        {
            _browserLabelFontSize = fontSize;
            _browserLabels.Clear();
        }
        string filter = _browserFilter.ToString().Trim();
        float width = ImGui.GetContentRegionAvail().X;
        int columns = Math.Max(1, (int)(width / (TileSize + 12f)));
        int column = 0;
        int loadsThisFrame = 0;

        for (int i = 0; i < entries.Length; i++)
        {
            var entry = entries[i];
            string name = entry.Name;
            if (filter.Length > 0 && !name.Contains(filter, StringComparison.OrdinalIgnoreCase))
                continue;
            if (column > 0)
                ImGui.SameLine();
            DrawTile(entry, i, ref loadsThisFrame);
            column = (column + 1) % columns;
        }
        if (snapshot is null)
            Gui.Colored(Gui.Muted, "Читаю папку…");
        else if (entries.Length == 0)
            Gui.Colored(Gui.Muted, "Пусто. Перетащи сюда картинки и звуки из Проводника или нажми «Импорт…».");

        // Свободное место: клик — снять выделение, ПКМ — меню.
        var rest = ImGui.GetContentRegionAvail();
        var size = new float2(MathF.Max(1f, rest.X), MathF.Max(30f, rest.Y));
        ImGui.InvisibleButton("##browser-empty"u8, in size);
        if (ImGui.IsItemClicked())
            _browserSelected = null;
        if (ImGui.BeginPopupContextItem("browser-context"u8))
        {
            DrawBrowserCreateMenu();
            ImGui.Separator();
            if (ImGui.MenuItem("Показать в Проводнике"u8))
                Shell.Reveal(_browserFolder);
            ImGui.EndPopup();
        }
    }

    private void DrawTile(BrowserDirectoryCache.Entry entry, int index, ref int loadsThisFrame)
    {
        string path = entry.Path, name = entry.Name, extension = entry.Extension;
        bool isFolder = entry.IsFolder;
        bool selected = string.Equals(path, _browserSelected, StringComparison.OrdinalIgnoreCase);

        ImGui.PushID(index);
        ImGui.BeginGroup();
        var start = ImGui.GetCursorScreenPos();
        var tile = new float2(TileSize, TileSize);
        if (selected)
        {
            var highlight = new float4(0.98f, 0.66f, 0.25f, 0.35f);
            ImGui.PushStyleColor(ImGuiCol.Button, in highlight);
        }
        float2? buttonSize = tile;
        ImGui.Button("##tile"u8, in buttonSize);
        if (selected)
            ImGui.PopStyleColor(1);
        bool clicked = ImGui.IsItemClicked();
        bool visible = ImGui.IsItemVisible();
        bool doubleClicked = ImGui.IsItemHovered() && ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left);

        // Перетаскивание файла: в сцену, на поле инспектора, в папку.
        if (!isFolder && ImGui.BeginDragDropSource())
        {
            _draggedAsset = path;
            ImGui.SetDragDropPayload("OWL_ASSET"u8, default, 0);
            ImGui.Text(name);
            ImGui.EndDragDropSource();
        }
        if (isFolder && ImGui.BeginDragDropTarget())
        {
            if (!ImGui.AcceptDragDropPayload("OWL_ASSET"u8).IsNull() && _draggedAsset is { } dragged)
                Defer(() => MoveAsset(dragged, path));
            ImGui.EndDragDropTarget();
        }
        if (ImGui.BeginPopupContextItem())
        {
            _browserSelected = path;
            DrawItemMenu(path, isFolder, extension);
            ImGui.EndPopup();
        }
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.DelayNormal))
            ImGui.SetTooltip(Path.GetRelativePath(ProjectDir, path));

        // Значок поверх кнопки: превью картинки или метка типа.
        var iconPosition = new float2(start.X + 6f, start.Y + 6f);
        ImGui.SetCursorScreenPos(in iconPosition);
        float inner = TileSize - 12f;
        Texture? thumbnail = visible && !isFolder && ImageExtensions.Contains(extension) ?
            GetThumbnail(path, entry.Stamp, ref loadsThisFrame) : null;
        if (thumbnail is not null)
        {
            float scale = MathF.Min(inner / thumbnail.Width, inner / thumbnail.Height);
            var imageSize = new float2(MathF.Max(1f, thumbnail.Width * scale), MathF.Max(1f, thumbnail.Height * scale));
            var centered = new float2(start.X + (TileSize - imageSize.X) / 2f, start.Y + (TileSize - imageSize.Y) / 2f);
            ImGui.SetCursorScreenPos(in centered);
            float2? uv0 = null;
            float2? uv1 = null;
            ImGui.Image(Gui.Texture(thumbnail.GlId), in imageSize, in uv0, in uv1);
        }
        else
        {
            var (badge, color) = Badge(isFolder, extension);
            var size = ImGui.CalcTextSize(badge);
            var centered = new float2(start.X + (TileSize - size.X) / 2f, start.Y + (TileSize - size.Y) / 2f);
            ImGui.SetCursorScreenPos(in centered);
            Gui.Colored(color, badge);
        }

        // Подпись под плиткой (обрезанная).
        var labelPosition = new float2(start.X, start.Y + TileSize + 2f);
        ImGui.SetCursorScreenPos(in labelPosition);
        if (!_browserLabels.TryGetValue(name, out string? label))
            _browserLabels[name] = label = Ellipsize(name, TileSize);
        Gui.Colored(selected ? Gui.AccentText : Gui.TextColor, label);
        ImGui.EndGroup();
        ImGui.PopID();

        if (clicked)
            _browserSelected = path;
        if (doubleClicked)
            Defer(() => OpenAsset(path, isFolder, extension));
    }

    private void DrawItemMenu(string path, bool isFolder, string extension)
    {
        if (ImGui.MenuItem("Открыть"u8))
            Defer(() => OpenAsset(path, isFolder, extension));
        if (extension == ".scene" && ImGui.MenuItem("Сделать стартовой сценой"u8))
        {
            Project.StartScene = ToAssetPath(path);
            SaveProjectSettings();
            EditorLog.Info("Игра будет начинаться со сцены " + Project.StartScene);
        }
        if ((ImageExtensions.Contains(extension) || extension == ".prefab") && ImGui.MenuItem("Поставить на сцену"u8, ""u8, false, ActiveScene is not null))
            Defer(() => DropAssetIntoScene(path, _sceneCamera.Position));
        if (ImGui.MenuItem("Переименовать…"u8))
            AskName("Новое имя", Path.GetFileName(path), name => RenameAsset(path, name));
        if (ImGui.MenuItem("Показать в Проводнике"u8))
            Shell.Reveal(path);
        ImGui.Separator();
        if (ImGui.MenuItem("Удалить…"u8))
            AskDelete(path);
    }

    private static (string Badge, float4 Color) Badge(bool isFolder, string extension) => isFolder
        ? ("ПАПКА", (Gui.IsLightTheme ? new float4(.51f,.35f,.08f,1f) : new float4(.95f,.8f,.4f,1f)))
        : extension switch
        {
            ".scene" => ("СЦЕНА", (Gui.IsLightTheme ? new float4(.10f,.34f,.52f,1f) : new float4(.55f,.8f,1f,1f))),
            ".prefab" => ("ПРЕФАБ", (Gui.IsLightTheme ? new float4(.12f,.41f,.30f,1f) : new float4(.55f,.95f,.75f,1f))),
            ".cs" => ("C#", (Gui.IsLightTheme ? new float4(.33f,.24f,.56f,1f) : new float4(.7f,.6f,1f,1f))),
            ".wav" or ".ogg" or ".mp3" => ("ЗВУК", (Gui.IsLightTheme ? new float4(.55f,.24f,.12f,1f) : new float4(1f,.65f,.5f,1f))),
            ".json" => ("JSON", Gui.Muted),
            ".ttf" or ".otf" => ("ШРИФТ", Gui.Muted),
            _ => (extension.TrimStart('.').ToUpperInvariant(), Gui.Muted),
        };

    private static string Ellipsize(string text, float width)
    {
        if (ImGui.CalcTextSize(text).X <= width)
            return text;
        for (int length = text.Length - 1; length > 1; length--)
        {
            string candidate = text[..length] + "…";
            if (ImGui.CalcTextSize(candidate).X <= width)
                return candidate;
        }
        return text[..1] + "…";
    }

    /// <summary>Двойной клик: папка — войти, сцена — открыть, префаб и картинка — на сцену, остальное — в Windows.</summary>
    private void OpenAsset(string path, bool isFolder, string extension)
    {
        if (isFolder)
        {
            SetBrowserFolder(path);
            return;
        }
        switch (extension)
        {
            case ".scene":
                OpenScene(ToAssetPath(path));
                break;
            case ".prefab":
                DropAssetIntoScene(path, _sceneCamera.Position);
                break;
            default:
                Shell.Open(path);
                break;
        }
    }

    // ---------- Список файлов ----------

    private void SetBrowserFolder(string path)
    {
        _browserFolder = path;
        _browserSelected = null;
        RefreshBrowser();
    }

    /// <summary>Перечитать папку в следующем кадре.</summary>
    private void RefreshBrowser()
    {
        _browserDirectories.Invalidate();
        _allAssetsAt = double.NegativeInfinity;
    }

    private BrowserDirectoryCache.Snapshot? GetBrowserEntries()
    {
        var snapshot = _browserDirectories.Get(_browserFolder);
        if (snapshot is not { Exists: false } ||
            string.Equals(_browserFolder, AssetsDir, StringComparison.OrdinalIgnoreCase))
            return snapshot;
        _browserFolder = AssetsDir;
        _browserSelected = null;
        return _browserDirectories.Get(_browserFolder);
    }
    /// <summary>Все файлы в Assets (пути внутри Assets через /). Перечитываются раз в 2 секунды.</summary>
    private string[] GetAllAssetFiles()
    {
        if (_time - _allAssetsAt < 2.0)
            return _allAssetFiles;
        _allAssetsAt = _time;
        try
        {
            _allAssetFiles = Directory.EnumerateFiles(AssetsDir, "*", SearchOption.AllDirectories)
                .Select(ToAssetPath)
                .Order(StringComparer.OrdinalIgnoreCase)
                .ToArray();
        }
        catch (Exception)
        {
            _allAssetFiles = [];
        }
        return _allAssetFiles;
    }

    private Texture? GetThumbnail(string path, DateTime stamp, ref int loadsThisFrame)
    {
        // Метка времени уже получена фоновым сканированием папки.
        if (_thumbnails.TryGetValue(path, out var cached) && cached.Stamp == stamp)
            return cached.Texture;
        if (loadsThisFrame >= 3)
            return null; // остальные догрузятся в следующих кадрах — без подвисаний
        loadsThisFrame++;
        cached.Texture?.Dispose();
        Texture? texture = null;
        try
        {
            texture = Texture.Load(path);
        }
        catch (Exception)
        {
            texture = null;
        }
        _thumbnails[path] = (stamp, texture);
        return texture;
    }

    private void DisposeThumbnails()
    {
        foreach (var (_, texture) in _thumbnails.Values)
            texture?.Dispose();
        _thumbnails.Clear();
    }

    // ---------- Пути ----------

    /// <summary>Полный путь → путь внутри Assets (через /), как его понимает Content.</summary>
    private string ToAssetPath(string fullPath) =>
        Path.GetRelativePath(AssetsDir, fullPath).Replace('\\', '/');

    /// <summary>Папка → путь внутри Assets (для новых сцен). Вне Assets — корень.</summary>
    private string ToAssetFolder(string folder)
    {
        if (!IsInside(folder, AssetsDir))
            return "";
        string relative = Path.GetRelativePath(AssetsDir, folder).Replace('\\', '/');
        return relative == "." ? "" : relative;
    }

    private static bool IsInside(string path, string folder)
    {
        string full = Path.GetFullPath(path).TrimEnd('\\', '/');
        string root = Path.GetFullPath(folder).TrimEnd('\\', '/');
        return full.Equals(root, StringComparison.OrdinalIgnoreCase)
            || full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    private bool IsRoot(string folder) =>
        string.Equals(Path.GetFullPath(folder).TrimEnd('\\'), AssetsDir.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)
        || string.Equals(Path.GetFullPath(folder).TrimEnd('\\'), ScriptsDir.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);

    private static string SafeFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        string cleaned = new(name.Trim().Select(c => invalid.Contains(c) ? '_' : c).ToArray());
        return cleaned.Length == 0 ? "Новый" : cleaned;
    }

    // ---------- Импорт и действия с файлами ----------

    /// <summary>Файлы из Проводника — копируются в открытую папку окна «Проект».</summary>
    public void ImportFiles(string[] paths)
    {
        string target = Directory.Exists(_browserFolder) && IsInside(_browserFolder, ProjectDir) ? _browserFolder : AssetsDir;
        int count = 0;
        foreach (string source in paths)
        {
            try
            {
                if (Directory.Exists(source))
                {
                    CopyDirectory(source, UniquePath(Path.Combine(target, Path.GetFileName(source))));
                    count++;
                }
                else if (File.Exists(source))
                {
                    if (IsInside(source, ProjectDir) && string.Equals(Path.GetDirectoryName(source), target, StringComparison.OrdinalIgnoreCase))
                        continue; // уже здесь
                    File.Copy(source, UniquePath(Path.Combine(target, Path.GetFileName(source))));
                    count++;
                }
            }
            catch (Exception exception)
            {
                EditorLog.Error($"Не удалось добавить «{Path.GetFileName(source)}»: {exception.Message}");
            }
        }
        if (count > 0)
        {
            EditorLog.Info($"Добавлено файлов: {count} → {Path.GetRelativePath(ProjectDir, target)}");
            RefreshBrowser();
        }
    }

    private static void CopyDirectory(string source, string target)
    {
        Directory.CreateDirectory(target);
        foreach (string file in Directory.GetFiles(source))
            File.Copy(file, Path.Combine(target, Path.GetFileName(file)));
        foreach (string folder in Directory.GetDirectories(source))
            CopyDirectory(folder, Path.Combine(target, Path.GetFileName(folder)));
    }

    /// <summary>Свободное имя: «hero.png» занято — «hero 2.png».</summary>
    private static string UniquePath(string path)
    {
        if (!File.Exists(path) && !Directory.Exists(path))
            return path;
        string folder = Path.GetDirectoryName(path)!;
        string name = Path.GetFileNameWithoutExtension(path);
        string extension = Path.GetExtension(path);
        for (int i = 2; ; i++)
        {
            string candidate = Path.Combine(folder, $"{name} {i}{extension}");
            if (!File.Exists(candidate) && !Directory.Exists(candidate))
                return candidate;
        }
    }

    private void MoveAsset(string source, string targetFolder)
    {
        try
        {
            if (string.Equals(Path.GetDirectoryName(source), targetFolder, StringComparison.OrdinalIgnoreCase))
                return;
            string destination = UniquePath(Path.Combine(targetFolder, Path.GetFileName(source)));
            File.Move(source, destination);
            WarnIfReferenced(source);
            if (ScenePath is { } scene && string.Equals(Path.Combine(AssetsDir, scene), source, StringComparison.OrdinalIgnoreCase))
                ScenePath = ToAssetPath(destination);
            RefreshBrowser();
            EditorLog.Info($"Перемещено: {Path.GetFileName(source)} → {Path.GetRelativePath(ProjectDir, targetFolder)}");
        }
        catch (Exception exception)
        {
            EditorLog.Error("Не удалось переместить: " + exception.Message);
        }
    }

    private void RenameAsset(string path, string newName)
    {
        newName = SafeFileName(newName);
        string folder = Path.GetDirectoryName(path)!;
        bool isFolder = Directory.Exists(path);
        if (!isFolder && Path.GetExtension(newName).Length == 0)
            newName += Path.GetExtension(path); // расширение не потеряем
        string destination = Path.Combine(folder, newName);
        if (string.Equals(destination, path, StringComparison.Ordinal))
            return;
        try
        {
            if (File.Exists(destination) || (Directory.Exists(destination) && !string.Equals(destination, path, StringComparison.OrdinalIgnoreCase)))
            {
                EditorLog.Warning("Файл с таким именем уже есть.");
                return;
            }
            if (isFolder)
                Directory.Move(path, destination);
            else
                File.Move(path, destination);
            WarnIfReferenced(path);
            if (ScenePath is { } scene && string.Equals(Path.Combine(AssetsDir, scene), path, StringComparison.OrdinalIgnoreCase))
                ScenePath = ToAssetPath(destination);
            RefreshBrowser();
        }
        catch (Exception exception)
        {
            EditorLog.Error("Не удалось переименовать: " + exception.Message);
        }
    }

    private void DeleteAsset(string path)
    {
        try
        {
            if (Directory.Exists(path))
                Directory.Delete(path, recursive: true);
            else if (File.Exists(path))
                File.Delete(path);
            if (string.Equals(path, _browserSelected, StringComparison.OrdinalIgnoreCase))
                _browserSelected = null;
            if (IsInside(_browserFolder, path))
                _browserFolder = Path.GetDirectoryName(path)!;
            WarnIfReferenced(path);
            RefreshBrowser();
            EditorLog.Info("Удалено: " + Path.GetRelativePath(ProjectDir, path));
        }
        catch (Exception exception)
        {
            EditorLog.Error("Не удалось удалить: " + exception.Message);
        }
    }

    /// <summary>Сцены ссылаются на файлы по пути — переименование картинки «отвяжет» её от спрайтов.</summary>
    private void WarnIfReferenced(string oldPath)
    {
        if (!IsInside(oldPath, AssetsDir))
            return;
        string relative = ToAssetPath(oldPath);
        string extension = Path.GetExtension(oldPath).ToLowerInvariant();
        if (extension is ".scene" or ".cs" or "")
            return;
        EditorLog.Warning($"Если «{relative}» использовался в сценах или префабах, там его нужно выбрать заново.");
    }
}
