using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace OwlEditor;

/* Перенос текстовых 2D-сцен Unity. Исходный проект читается, но никогда не запускается и не изменяется. */
internal static class UnityMigration
{
    internal sealed record ProjectInfo(string Name, string Company, int Width, int Height);
    internal sealed record Result(string Folder, string Report, int Scenes, int Objects, int Sprites, int Scripts, int Assets, int Prefabs = 0, int AdaptedScripts = 0, int ConnectedScripts = 0);
    private sealed record Doc(int ClassId, long Id, string Kind, string Body);
    private sealed record Asset(string Relative, string Guid, string Meta);
    private sealed record Node(long UnityId, long TransformId, long ParentTransformId, JsonObject Data, Vector2 Position, float Rotation, Vector2 Scale);
    private static readonly HashSet<string> Supported = new(StringComparer.OrdinalIgnoreCase)
        { ".png", ".jpg", ".jpeg", ".bmp", ".tga", ".wav", ".txt", ".json", ".xml", ".csv", ".bytes", ".html", ".htm", ".md", ".yaml" };
    private static readonly HashSet<string> Images = new(StringComparer.OrdinalIgnoreCase)
        { ".png", ".jpg", ".jpeg", ".bmp", ".tga" };
    private static readonly Regex Header = new(@"(?m)^--- !u!(\d+) &(-?\d+)(?:[ \t]+stripped)?[ \t]*\r?\n([A-Za-z0-9_]+):[ \t]*\r?\n", RegexOptions.Compiled);
    private const float Units = 100f;

    public static bool IsUnityFolder(string path)
    {
        try
        {
            if (!Path.IsPathFullyQualified(path)) return false;
            EnsureNoLinks(Path.GetFullPath(path));
            string assets = Path.Combine(path, "Assets");
            string version = Path.Combine(path, "ProjectSettings", "ProjectVersion.txt");
            EnsureNoLinks(assets);
            EnsureNoLinks(version);
            return Directory.Exists(assets) && File.Exists(version);
        }
        catch (Exception) { return false; }
    }

    private static void EnsureNoLinks(string path)
    {
        for (string? p = Path.GetFullPath(path); p is not null; p = Path.GetDirectoryName(p))
        {
            if ((Directory.Exists(p) || File.Exists(p)) && File.GetAttributes(p).HasFlag(FileAttributes.ReparsePoint))
                throw new IOException("Символическая ссылка или точка соединения не поддерживается: " + p);
        }
    }

    private static bool Within(string root, string path)
    {
        string relative = Path.GetRelativePath(root, path);
        return relative == "." || (relative != ".." && !relative.StartsWith(".." + Path.DirectorySeparatorChar)
            && !Path.IsPathRooted(relative));
    }

    public static ProjectInfo ReadInfo(string source)
    {
        if (!IsUnityFolder(source)) throw new InvalidDataException("Выбери корень проекта Unity (Assets и ProjectSettings/ProjectVersion.txt).");
        string settings = Path.Combine(source, "ProjectSettings", "ProjectSettings.asset");
        string text = ReadOptional(settings);
        string name = Value(text, "productName", Path.GetFileName(Path.TrimEndingDirectorySeparator(source)));
        string company = Value(text, "companyName", "");
        int width = Math.Clamp(Int(text, "defaultScreenWidth", 1280), 16, 8192);
        int height = Math.Clamp(Int(text, "defaultScreenHeight", 720), 16, 8192);
        return new(name, company, width, height);
    }

    /* Создание во временной соседней папке; перенос на окончательное место только после готового отчёта. */
    public static Result Import(string source, string destinationParent, string folderName, ProjectInfo info,
        Func<string, ProjectInfo, string> creator, bool trustScripts = false)
    {
        if (!IsUnityFolder(source)) throw new InvalidDataException("Папка не является проектом Unity.");
        if (!Path.IsPathFullyQualified(destinationParent)) throw new ArgumentException("Укажи полный путь к папке назначения.");
        if (string.IsNullOrWhiteSpace(folderName) || folderName is "." or ".." || folderName != Path.GetFileName(folderName)
            || folderName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || folderName.EndsWith('.') || folderName.EndsWith(' '))
            throw new ArgumentException("Недопустимое имя папки проекта.");
        source = Path.GetFullPath(source);
        destinationParent = Path.GetFullPath(destinationParent);
        string destination = Path.GetFullPath(Path.Combine(destinationParent, folderName));
        EnsureNoLinks(destinationParent);
        EnsureNoLinks(destination);
        if (Within(source, destination) || Within(destination, source))
            throw new IOException("Новый проект должен находиться отдельно от исходного проекта Unity.");
        if (Directory.Exists(destination) || File.Exists(destination))
            throw new IOException("Папка назначения уже существует. Выбери другое название или место.");
        Directory.CreateDirectory(destinationParent);
        string staging = Path.Combine(destinationParent, ".owl-migration-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(staging);
        try
        {
            string project = Path.GetFullPath(creator(staging, info));
            if (project != Path.Combine(staging, folderName) || !Directory.Exists(project))
                throw new IOException("Шаблон создал проект не в ожидаемой папке.");
            EnsureNoLinks(project);
            var report = new List<string>();
            var result = Populate(source, project, report, trustScripts);
            Directory.Move(project, destination);
            return result with { Folder = destination, Report = Path.Combine(destination, "Unity-Migration.md") };
        }
        finally
        {
            // Удаляем исключительно собственную временную папку, не целевой и не исходный проект.
            try { if (Directory.Exists(staging)) Directory.Delete(staging, true); } catch (IOException) { }
        }
    }

    private static Result Populate(string source, string project, List<string> report, bool trustScripts)
    {
        string assetsRoot = Path.Combine(source, "Assets");
        string destAssets = Path.Combine(project, "Assets");
        string archive = Path.Combine(project, "UnitySource");
        Directory.CreateDirectory(archive);
        // Архив не участвует в компиляции; код и настройки проверяются вручную, а не исполняются при импорте.
        string csproj = Directory.GetFiles(project, "*.csproj").Single();
        string xml = File.ReadAllText(csproj);
        if (!xml.Contains("</Project>", StringComparison.Ordinal)) throw new InvalidDataException("Нет корректного файла проекта.");
        xml = xml.Replace("</Project>", "  <ItemGroup>\n    <Compile Remove=\"UnitySource\\**\\*.cs\" />\n    <Compile Remove=\"UnityAdapted\\**\\*.cs\" />\n  </ItemGroup>\n</Project>", StringComparison.Ordinal);
        File.WriteAllText(csproj, xml, new UTF8Encoding(false));

        var guidMap = new Dictionary<string, Asset>(StringComparer.OrdinalIgnoreCase);
        var duplicateGuids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var scripts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var sceneFiles = new List<string>();
        var prefabFiles = new List<string>();
        var scriptSources = new List<UnityScriptMigration.Source>();
        var duplicateScriptGuids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int scriptCount = 0, assetCount = 0;
        foreach (string file in Walk(assetsRoot, report))
        {
            string relative = Relative(assetsRoot, file);
            string extension = Path.GetExtension(file);
            if (extension.Equals(".meta", StringComparison.OrdinalIgnoreCase)) continue;
            string meta = ReadOptional(file + ".meta", report);
            string guid = Value(meta, "guid", "");
            if (extension.Equals(".cs", StringComparison.OrdinalIgnoreCase))
            {
                Copy(file, Path.Combine(archive, "Assets", relative));
                if (meta.Length != 0) File.WriteAllText(Path.Combine(archive, "Assets", relative) + ".meta", meta);
                scriptCount++;
                if (guid.Length != 0 && !scripts.TryAdd(guid, relative)) duplicateScriptGuids.Add(guid);
                scriptSources.Add(new(relative, File.ReadAllText(file), guid));
                if (relative.Split('/').Any(s => s.Equals("Editor", StringComparison.OrdinalIgnoreCase)))
                    report.Add("Скрипт Unity Editor сохранён только как исходник: " + relative);
            }
            else if (extension.Equals(".unity", StringComparison.OrdinalIgnoreCase))
            {
                sceneFiles.Add(file);
                Copy(file, Path.Combine(archive, "Assets", relative));
                if (meta.Length != 0) File.WriteAllText(Path.Combine(archive, "Assets", relative) + ".meta", meta);
            }
            else if (extension.Equals(".prefab", StringComparison.OrdinalIgnoreCase))
            {
                prefabFiles.Add(file);
                Copy(file, Path.Combine(archive, "Assets", relative));
                if (meta.Length != 0) File.WriteAllText(Path.Combine(archive, "Assets", relative) + ".meta", meta);
            }
            else if (Supported.Contains(extension))
            {
                string mapped = relative;
                string output = Path.Combine(destAssets, mapped);
                if (File.Exists(output) || Directory.Exists(output))
                {
                    mapped = "UnityImported/" + relative;
                    output = Path.Combine(destAssets, mapped);
                    report.Add($"Ресурс «{relative}» перенесён в «{mapped}», чтобы не заменить файл шаблона.");
                }
                Copy(file, output);
                assetCount++;
                if (guid.Length != 0 && !guidMap.TryAdd(guid, new(mapped, guid, meta)))
                {
                    duplicateGuids.Add(guid);
                    report.Add($"Повторяющийся Unity GUID {guid}: {relative}. Автоматическая ссылка отключена.");
                }
                if (meta.Length != 0)
                {
                    string metaOutput = Path.Combine(archive, "Assets", relative) + ".meta";
                    Directory.CreateDirectory(Path.GetDirectoryName(metaOutput)!);
                    File.WriteAllText(metaOutput, meta);
                }
            }
            else
            {
                report.Add("Формат не перенесён автоматически: Assets/" + relative);
                // Текстовые настройки компонентов и пакетов полезны как справка, но не как ресурсы движка.
                if (new[] { ".prefab", ".asset", ".anim", ".controller", ".mat", ".asmdef", ".asmref", ".shader" }
                    .Contains(extension, StringComparer.OrdinalIgnoreCase))
                {
                    Copy(file, Path.Combine(archive, "Assets", relative));
                    if (meta.Length != 0) File.WriteAllText(Path.Combine(archive, "Assets", relative) + ".meta", meta);
                }
            }
        }
        foreach (string guid in duplicateGuids) guidMap.Remove(guid);
        var connected = new Dictionary<string, UnityScriptMigration.Adapted>(StringComparer.OrdinalIgnoreCase);
        int adaptedCount = 0, connectedCount = 0;
        var adaptedScripts = UnityScriptMigration.Adapt(scriptSources);
        foreach (var script in adaptedScripts)
        {
            string adaptedPath = Path.Combine(project, "UnityAdapted", "Assets", script.Relative);
            Directory.CreateDirectory(Path.GetDirectoryName(adaptedPath)!);
            File.WriteAllText(adaptedPath, script.Code, new UTF8Encoding(false));
            if (script.Compatible)
            {
                adaptedCount++;
                if (trustScripts)
                {
                    string target = Path.Combine(project, "Scripts", "UnityMigrated", script.Relative);
                    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                    File.WriteAllText(target, script.Code, new UTF8Encoding(false));
                    connectedCount++;
                    if (script.ComponentType is not null && script.Guid.Length != 0 && !duplicateScriptGuids.Contains(script.Guid))
                        connected.TryAdd(script.Guid, script);
                }
            }
            report.Add($"C# «{script.Relative}»: {(script.Compatible ? (trustScripts ? "подключён" : "готов к проверке") : "не подключён")}. " + string.Join(" ", script.Diagnostics));
        }
        foreach (string guid in duplicateScriptGuids) report.Add($"Повторяющийся GUID скрипта {guid}: автоматические привязки отключены.");

        foreach (string path in new[] { "ProjectSettings/ProjectVersion.txt", "ProjectSettings/ProjectSettings.asset",
            "ProjectSettings/EditorBuildSettings.asset", "ProjectSettings/TagManager.asset", "Packages/manifest.json", "Packages/packages-lock.json" })
        {
            string file = Path.Combine(source, path);
            if (File.Exists(file) && !IsLink(file) && !IsLink(Path.GetDirectoryName(file)!))
                Copy(file, Path.Combine(archive, path));
            else if (File.Exists(file)) report.Add("Пропущена ссылка: " + path);
        }
        string manifest = ReadOptional(Path.Combine(source, "Packages", "manifest.json"), report);
        if (manifest.Length > 0) report.Add("Packages/manifest.json сохранён для справки. Пакеты Unity не подключаются автоматически.");

        var settings = JsonNode.Parse(File.ReadAllText(Path.Combine(project, "project.owl"))) as JsonObject
            ?? throw new InvalidDataException("Шаблон не создал project.owl.");
        int height = settings["Height"]?.GetValue<int>() ?? 720;
        var sceneMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var tagLayers = ReadLayers(ReadOptional(Path.Combine(source, "ProjectSettings", "TagManager.asset"), report));
        int objects = 0, sprites = 0;
        foreach (string file in sceneFiles.OrderBy(s => s, StringComparer.OrdinalIgnoreCase))
        {
            string relative = Relative(assetsRoot, file);
            try
            {
                var scene = ConvertScene(File.ReadAllText(file), relative, guidMap, scripts, connected, tagLayers, height, report,
                    out int count, out int spriteCount);
                if (scene is null) continue;
                string mapped = "Scenes/Unity/" + Path.ChangeExtension(relative, ".scene").Replace('\\', '/');
                string output = Path.Combine(destAssets, mapped);
                Directory.CreateDirectory(Path.GetDirectoryName(output)!);
                File.WriteAllText(output, scene.ToJsonString(new() { WriteIndented = true }), new UTF8Encoding(false));
                sceneMap["Assets/" + relative] = mapped;
                objects += count;
                sprites += spriteCount;
                report.Add($"Сцена «{relative}»: {count} объектов, {spriteCount} спрайтов.");
            }
            catch (Exception exception) when (exception is IOException or ArgumentException or FormatException or InvalidOperationException or OverflowException)
            {
                report.Add($"Сцена «{relative}» не преобразована: {exception.Message}. Исходник сохранён в UnitySource.");
            }
        }
        int prefabCount = 0;
        foreach (string file in prefabFiles.OrderBy(s => s, StringComparer.OrdinalIgnoreCase))
        {
            string relative = Relative(assetsRoot, file);
            try
            {
                var prefab = ConvertScene(File.ReadAllText(file), relative, guidMap, scripts, connected, tagLayers, height, report,
                    out int count, out int spriteCount, isPrefab: true);
                if (prefab is null) continue;
                string mapped = "Prefabs/Unity/" + relative;
                string output = Path.Combine(destAssets, mapped);
                Directory.CreateDirectory(Path.GetDirectoryName(output)!);
                File.WriteAllText(output, prefab.ToJsonString(new() { WriteIndented = true }), new UTF8Encoding(false));
                prefabCount++;
                report.Add($"Префаб «{relative}»: {count} объектов, {spriteCount} спрайтов, файл {mapped}.");
            }
            catch (Exception exception) when (exception is IOException or ArgumentException or FormatException or InvalidOperationException or OverflowException)
            {
                report.Add($"Префаб «{relative}» не преобразован: {exception.Message}. Исходник сохранён в UnitySource.");
            }
        }
        string buildSettings = ReadOptional(Path.Combine(source, "ProjectSettings", "EditorBuildSettings.asset"), report);
        string? start = null;
        foreach (Match match in Regex.Matches(buildSettings, @"(?m)^[ \t]*-[ \t]*enabled:[ \t]*1[ \t]*\r?\n[ \t]*path:[ \t]*(.+?)\s*$"))
        {
            string unityPath = Unquote(match.Groups[1].Value.Trim()).Replace('\\', '/');
            if (sceneMap.TryGetValue(unityPath, out start)) break;
            report.Add("Стартовая сцена Build Settings недоступна: " + unityPath);
        }
        start ??= sceneMap.Values.FirstOrDefault();
        if (start is not null) settings["StartScene"] = start;
        else report.Add("Нет преобразованных сцен. Оставлена пустая стартовая сцена шаблона.");
        string sourceSettings = ReadOptional(Path.Combine(source, "ProjectSettings", "ProjectSettings.asset"), report);
        if (Value(sourceSettings, "resizableWindow", "") is "0" or "1")
            settings["Resizable"] = Int(sourceSettings, "resizableWindow", 1) != 0;
        if (Value(sourceSettings, "bundleVersion", "") is { Length: > 0 } version)
            report.Add("Версия Unity из настроек: " + version + ". Проверь её перед выпуском.");
        File.WriteAllText(Path.Combine(project, "project.owl"), settings.ToJsonString(new() { WriteIndented = true }), new UTF8Encoding(false));
        // Удаляем только демонстрационный скрипт пустого нового шаблона, если его создал редактор.
        string demo = Path.Combine(project, "Scripts", "Rotator.cs");
        if (File.Exists(demo)) File.Delete(demo);
        var markdown = new StringBuilder("# Отчёт о переносе Unity → Polar Owl Engine\n\n");
        markdown.AppendLine($"- Сцен: {sceneMap.Count} из {sceneFiles.Count}\n- Объектов: {objects}\n- Спрайтов: {sprites}\n- Ресурсов: {assetCount}\n- Исходных C#-скриптов: {scriptCount}\n- Префабов: {prefabCount} из {prefabFiles.Count}\n- C# прошли адаптацию и компиляцию: {adaptedCount}\n- C# подключено к проекту: {connectedCount}");
        markdown.AppendLine($"- Стартовая сцена: {start ?? "Scenes/Main.scene"}\n\n");
        markdown.AppendLine("Это частичный перенос 2D, не полная конвертация. Первоначальный C# хранится в UnitySource/Assets. Переписанный C# и диагностика – в UnityAdapted/Assets и этом отчёте. Только при явном доверии прошедшие проверку файлы копируются в Scripts/UnityMigrated; мастер никогда не запускает код. Нативный API Engine.UnityMigration сохраняет Unity-единицы и Y вверх в скрипте, переводя их в сцену (100 px/ед., Y вниз), не переключая камеру UnityCompat. Поддержаны базовые callback, простые поля, векторы/Mathf и ограниченный ввод; порядок Awake и другие детали жизненного цикла могут отличаться. GetAxis не сглаживается. Нестандартные оси, 3D, UI, физика, корутины, материалы, пакеты, вложенные префабы и ссылки на них требуют ручной адаптации. Компиляция не подтверждает поведение; проверь сцены и скрипты перед выпуском.\n\n## Подробности");
        foreach (string line in report) markdown.AppendLine("- " + line.Replace('\r', ' ').Replace('\n', ' '));
        string reportPath = Path.Combine(project, "Unity-Migration.md");
        File.WriteAllText(reportPath, markdown.ToString(), new UTF8Encoding(false));
        return new(project, reportPath, sceneMap.Count, objects, sprites, scriptCount, assetCount, prefabCount, adaptedCount, connectedCount);
    }

    private static JsonObject? ConvertScene(string text, string name, Dictionary<string, Asset> assets,
        Dictionary<string, string> scripts, Dictionary<string, UnityScriptMigration.Adapted> connected, Dictionary<string, int> layers, int height, List<string> report,
        out int count, out int spriteCount, bool isPrefab = false)
    {
        count = spriteCount = 0;
        var matches = Header.Matches(text);
        string kind = isPrefab ? "Префаб" : "Сцена";
        if (!text.TrimStart('\uFEFF', ' ', '\r', '\n').StartsWith("%YAML", StringComparison.Ordinal) || matches.Count == 0)
        {
            report.Add($"{kind} «{name}»: не текстовый Unity YAML или неизвестный формат.");
            return null;
        }
        var docs = new List<Doc>();
        var byId = new Dictionary<long, Doc>();
        for (int i = 0; i < matches.Count; i++)
        {
            Match m = matches[i];
            int begin = m.Index + m.Length;
            int end = i + 1 == matches.Count ? text.Length : matches[i + 1].Index;
            var doc = new Doc(int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), long.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture),
                m.Groups[3].Value, text[begin..end]);
            if (!byId.TryAdd(doc.Id, doc)) throw new InvalidDataException("Повторяющийся fileID.");
            docs.Add(doc);
        }
        if (isPrefab && (docs.Any(d => d.ClassId == 1001) || matches.Any(m => m.Value.Contains(" stripped", StringComparison.Ordinal))))
        {
            report.Add($"Префаб «{name}»: вложенный префаб/вариант не преобразован; исключена потеря его вложений.");
            return null;
        }
        var transforms = docs.Where(d => d.ClassId is 4 or 224).GroupBy(d => Ref(d.Body, "m_GameObject"))
            .ToDictionary(g => g.Key, g => g.First());
        var nodes = new Dictionary<long, Node>();
        var byTransform = new Dictionary<long, Node>();
        var output = new JsonArray();
        foreach (var obj in docs.Where(d => d.ClassId == 1))
        {
            if (!transforms.TryGetValue(obj.Id, out var tr))
            {
                report.Add($"{kind} «{name}»: объект {obj.Id} без Transform пропущен.");
                continue;
            }
            var p = Map(tr.Body, "m_LocalPosition"); var q = Map(tr.Body, "m_LocalRotation"); var s = Map(tr.Body, "m_LocalScale");
            float z = Number(p, "z", 0), qx = Number(q, "x", 0), qy = Number(q, "y", 0), qz = Number(q, "z", 0), qw = Number(q, "w", 1);
            if (Math.Abs(z) > .0001f || Math.Abs(qx) > .0001f || Math.Abs(qy) > .0001f || tr.ClassId == 224)
                report.Add($"{kind} «{name}»: объект «{Value(obj.Body, "m_Name", obj.Id.ToString())}» имеет Z/3D/RectTransform. Восстановлены только 2D-координаты.");
            var position = new Vector2(Number(p, "x", 0) * Units, -Number(p, "y", 0) * Units);
            float rotation = -MathF.Atan2(2 * (qw*qz + qx*qy), 1 - 2*(qy*qy + qz*qz));
            var scale = new Vector2(Number(s, "x", 1), Number(s, "y", 1));
            int id = nodes.Count + 1;
            var data = new JsonObject
            {
                ["id"] = id, ["name"] = Value(obj.Body, "m_Name", "GameObject"), ["tag"] = Value(obj.Body, "m_TagString", "Untagged"),
                ["active"] = Int(obj.Body, "m_IsActive", 1) != 0, ["position"] = Vec(position), ["rotation"] = rotation,
                ["scale"] = Vec(scale), ["components"] = new JsonArray()
            };
            var node = new Node(obj.Id, tr.Id, Ref(tr.Body, "m_Father"), data, position, rotation, scale);
            nodes.Add(obj.Id, node);
            byTransform.TryAdd(tr.Id, node);
            output.Add(data);
        }
        foreach (var node in nodes.Values)
        {
            if (node.ParentTransformId == 0) continue;
            var seen = new HashSet<long> { node.TransformId };
            bool cycle = false;
            long parentId = node.ParentTransformId;
            for (long cursor = parentId; cursor != 0 && byTransform.TryGetValue(cursor, out var current); cursor = current.ParentTransformId)
                if (!seen.Add(cursor)) { cycle = true; break; }
            if (!cycle && byTransform.TryGetValue(parentId, out var parent))
                node.Data["parent"] = parent.Data["id"]!.GetValue<int>();
            else
                report.Add($"{kind} «{name}»: отсутствующий/циклический родитель у «{node.Data["name"]}»; объект оставлен корневым.");
        }

        if (isPrefab && (nodes.Count == 0 || nodes.Values.Count(n => n.Data["parent"] is null) != 1
            || nodes.Values.Any(n => n.ParentTransformId != 0 && n.Data["parent"] is null)))
        {
            report.Add($"Префаб «{name}»: не удалось восстановить единственный корень и всю иерархию.");
            return null;
        }
        count = nodes.Count;
        var camera = new JsonObject { ["position"] = new JsonArray(0, 0), ["zoom"] = 1, ["rotation"] = 0 };
        JsonNode? clearColor = "#1B1F2AFF";
        bool cameraChosen = false;
        int nextId = count + 1;
        // Предпочитаем активную MainCamera; остальные камеры и компоненты перечисляем в отчёте.
        var cameras = docs.Where(d => d.ClassId == 20 && !isPrefab).OrderByDescending(d =>
            nodes.TryGetValue(Ref(d.Body, "m_GameObject"), out var n) && n.Data["tag"]!.GetValue<string>() == "MainCamera");
        foreach (var doc in cameras)
        {
            if (cameraChosen || !nodes.TryGetValue(Ref(doc.Body, "m_GameObject"), out var n)
                || Int(doc.Body, "m_Enabled", 1) == 0 || !n.Data["active"]!.GetValue<bool>()
                || Int(doc.Body, "orthographic", 0) != 1)
            {
                report.Add($"{kind} «{name}»: дополнительная, выключенная или перспективная камера требует ручной настройки.");
                continue;
            }
            float size = Float(doc.Body, "orthographic size", 5f);
            if (!float.IsFinite(size) || size <= 0f) continue;
            Vector2 pos = n.Position; float rot = n.Rotation;
            var seen = new HashSet<long> { n.TransformId };
            for (long parentId = n.ParentTransformId; parentId != 0 && byTransform.TryGetValue(parentId, out var p) && seen.Add(parentId); parentId = p.ParentTransformId)
            {
                pos = Vector2.Transform(pos * p.Scale, Matrix3x2.CreateRotation(p.Rotation)) + p.Position;
                rot += p.Rotation;
            }
            camera["position"] = Vec(pos); camera["rotation"] = rot; camera["zoom"] = height / (2 * size * Units);
            clearColor = Color(Map(doc.Body, "m_BackGroundColor"), "#1B1F2AFF");
            cameraChosen = true;
        }

        foreach (var doc in docs)
        {
            if (doc.ClassId is 1 or 4 or 224 || doc.ClassId == 20 && !isPrefab) continue;
            if (doc.ClassId == 212 && nodes.TryGetValue(Ref(doc.Body, "m_GameObject"), out var n))
            {
                var reference = Map(doc.Body, "m_Sprite");
                string guid = reference.GetValueOrDefault("guid", "");
                long fileId = Long(reference.GetValueOrDefault("fileID", "0"));
                if (guid.Length == 0 || !assets.TryGetValue(guid, out var asset)
                    || !Images.Contains(Path.GetExtension(asset.Relative))
                    || Int(asset.Meta, "spriteMode", 0) != 1 || fileId != 21300000
                    || Int(doc.Body, "m_DrawMode", 0) != 0)
                {
                    report.Add($"{kind} «{name}»: спрайт «{n.Data["name"]}» не восстановлен (атлас, нестандартный Sprite или нет GUID).");
                    continue;
                }
                float ppu = Float(asset.Meta, "spritePixelsToUnits", Units);
                if (ppu <= 0f || !float.IsFinite(ppu)) ppu = Units;
                int align = Int(asset.Meta, "alignment", 0);
                Vector2 pivot = align switch {
                    1 => new(0,0), 2 => new(.5f,0), 3 => new(1,0), 4 => new(0,.5f), 5 => new(1,.5f),
                    6 => new(0,1), 7 => new(.5f,1), 8 => new(1,1),
                    9 => new(Number(Map(asset.Meta, "spritePivot"), "x", .5f), 1-Number(Map(asset.Meta, "spritePivot"), "y", .5f)),
                    _ => new(.5f,.5f)
                };
                var component = new JsonObject
                {
                    ["type"] = "Engine.Components.SpriteRenderer", ["Texture"] = "texture|" + asset.Relative + "|" + (Int(asset.Meta, "filterMode", 1) == 0),
                    ["Pivot"] = Vec(pivot), ["Color"] = Color(Map(doc.Body, "m_Color"), "#FFFFFFFF"),
                    ["FlipX"] = Int(doc.Body, "m_FlipX", 0) != 0, ["FlipY"] = Int(doc.Body, "m_FlipY", 0) != 0,
                    ["Order"] = Int(doc.Body, "m_SortingOrder", 0), ["enabled"] = Int(doc.Body, "m_Enabled", 1) != 0,
                };
                string layerId = Value(doc.Body, "m_SortingLayerID", "0");
                if (layers.TryGetValue(layerId, out int layer)) component["Layer"] = layer;
                else if (layerId != "0") report.Add($"{kind} «{name}»: слой сортировки {layerId} требует проверки.");
                if (MathF.Abs(ppu-Units) < .001f)
                    ((JsonArray)n.Data["components"]!).Add(component);
                else
                {
                    // Отдельный визуальный дочерний объект сохраняет размеры исходной иерархии Transform.
                    output.Add(new JsonObject { ["id"] = nextId++, ["parent"] = n.Data["id"]!.GetValue<int>(),
                        ["name"] = n.Data["name"]!.GetValue<string>() + " · Sprite", ["position"] = new JsonArray(0,0),
                        ["scale"] = new JsonArray(Units/ppu,Units/ppu), ["components"] = new JsonArray(component) });
                }
                spriteCount++;
                report.Add($"{kind} «{name}»: спрайт «{n.Data["name"]}» – материал/маски Unity не перенесены.");
            }
            else if (doc.ClassId == 114)
            {
                string guid = Map(doc.Body, "m_Script").GetValueOrDefault("guid", "");
                scripts.TryGetValue(guid, out string? script);
                if (nodes.TryGetValue(Ref(doc.Body, "m_GameObject"), out var owner)
                    && connected.TryGetValue(guid, out var adapted) && adapted.ComponentType is { } type)
                {
                    var fields = new JsonObject();
                    foreach (var (field, fieldType) in adapted.Fields)
                    {
                        if (ReadScriptField(doc.Body, field, fieldType) is { } value) fields[field] = value;
                        else if (Value(doc.Body, field, "!MISSING!") != "!MISSING!")
                            report.Add($"{kind} «{name}»: поле {type}.{field} не распознано; сохранено только в исходнике.");
                    }
                    var component = new JsonObject { ["type"] = type, ["enabled"] = Int(doc.Body, "m_Enabled", 1) != 0 };
                    if (fields.Count != 0) component["unityFields"] = fields;
                    ((JsonArray)owner.Data["components"]!).Add(component);
                    report.Add($"{kind} «{name}»: компонент {type} привязан по GUID; простых полей: {fields.Count}. Остальные поля и ссылки проверь по исходнику fileID {doc.Id}.");
                }
                else report.Add($"{kind} «{name}»: MonoBehaviour {script ?? guid} (fileID {doc.Id}) требует ручной привязки и проверки полей.");
            }
            else
                report.Add($"{kind} «{name}»: {doc.Kind} (Unity classID {doc.ClassId}, fileID {doc.Id}) не преобразован.");
        }
        return isPrefab
            ? new JsonObject { ["format"] = 1, ["type"] = "prefab", ["objects"] = output }
            : new JsonObject { ["format"] = 1, ["type"] = "scene", ["camera"] = camera, ["clearColor"] = clearColor, ["objects"] = output };
    }

    private static JsonNode? ReadScriptField(string body, string field, string type)
    {
        string raw = Value(body, field, "!MISSING!");
        if (raw == "!MISSING!") return null;
        switch (type)
        {
            case "bool": return raw is "0" or "1" ? JsonValue.Create(raw == "1") : null;
            case "int": return int.TryParse(raw, CultureInfo.InvariantCulture, out int i) ? JsonValue.Create(i) : null;
            case "float": return float.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out float f) && float.IsFinite(f) ? JsonValue.Create(f) : null;
            case "double": return double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out double d) && double.IsFinite(d) ? JsonValue.Create(d) : null;
            case "string": return raw.StartsWith('{') || raw.StartsWith('[') || raw is "|" or ">" ? null : JsonValue.Create(raw);
            case "Engine.UnityMigration.Vector2":
            case "Engine.UnityMigration.Vector3":
                var map = Map(body, field);
                if(!map.ContainsKey("x") || !map.ContainsKey("y")) return null;
                return type.EndsWith("Vector3", StringComparison.Ordinal)
                    ? new JsonArray(Number(map,"x",0),Number(map,"y",0),Number(map,"z",0))
                    : new JsonArray(Number(map,"x",0),Number(map,"y",0));
            default: return null;
        }
    }

    private static Dictionary<string, int> ReadLayers(string text)
    {
        var result = new Dictionary<string, int>();
        var lines = text.Split("m_SortingLayers:", 2);
        if (lines.Length == 2)
        {
            foreach (Match m in Regex.Matches(lines[1], @"(?m)^[ \t]*uniqueID:[ \t]*(-?\d+)"))
                result.TryAdd(m.Groups[1].Value, result.Count);
        }
        return result;
    }

    private static bool IsLink(string path) => File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint);
    private static IEnumerable<string> Walk(string root, List<string> report)
    {
        var pending = new Stack<string>();
        pending.Push(root);
        while (pending.TryPop(out string? folder))
        {
            if (IsLink(folder)) { report.Add("Пропущена ссылка: " + folder); continue; }
            foreach (var path in Directory.EnumerateFiles(folder).OrderBy(s => s, StringComparer.OrdinalIgnoreCase))
            {
                if (IsLink(path)) { report.Add("Пропущена ссылка: " + path); continue; }
                yield return path;
            }
            foreach (var path in Directory.EnumerateDirectories(folder).OrderByDescending(s => s, StringComparer.OrdinalIgnoreCase))
                pending.Push(path);
        }
    }
    private static string Relative(string root, string file) => Path.GetRelativePath(root,file).Replace('\\','/');
    private static void Copy(string source, string target)
    {
        EnsureNoLinks(source);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.Copy(source, target, false);
    }
    private static string ReadOptional(string path, List<string>? report = null)
    {
        if (!File.Exists(path)) return "";
        try { EnsureNoLinks(path); return File.ReadAllText(path); }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        { report?.Add("Не прочитан файл «" + path + "»: " + exception.Message); return ""; }
    }
    private static string Value(string text, string key, string fallback)
    {
        var m = Regex.Match(text, @"(?m)^[ \t]*" + Regex.Escape(key) + @":[ \t]*([^\r\n]*)\r?$");
        if (!m.Success) return fallback;
        return Unquote(m.Groups[1].Value.Trim());
    }
    private static string Unquote(string value)
    {
        if (value.Length >= 2 && value[0] == '"' && value[^1] == '"')
        {
            try { return System.Text.Json.JsonSerializer.Deserialize<string>(value) ?? ""; } catch (System.Text.Json.JsonException) { }
            return value[1..^1];
        }
        if (value.Length >= 2 && value[0] == '\'' && value[^1] == '\'') return value[1..^1].Replace("''", "'");
        return value;
    }
    private static Dictionary<string, string> Map(string text, string key)
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        string value = Value(text, key, "");
        if (!value.StartsWith('{') || !value.EndsWith('}')) return result;
        foreach (string part in value[1..^1].Split(','))
        {
            string[] kv = part.Split(':', 2);
            if (kv.Length == 2) result[kv[0].Trim()] = kv[1].Trim();
        }
        return result;
    }
    private static long Long(string value) => long.TryParse(value, CultureInfo.InvariantCulture, out long v) ? v : 0;
    private static long Ref(string text, string key) => Long(Map(text, key).GetValueOrDefault("fileID", "0"));
    private static int Int(string text, string key, int fallback) =>
        int.TryParse(Value(text,key,""), CultureInfo.InvariantCulture, out int n) ? n : fallback;
    private static float Float(string text, string key, float fallback) =>
        ParseFloat(Value(text,key,""), fallback);
    private static float Number(Dictionary<string,string> map, string key, float fallback) =>
        ParseFloat(map.GetValueOrDefault(key,""), fallback);
    private static float ParseFloat(string value, float fallback) =>
        float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out float f) && float.IsFinite(f) && Math.Abs(f) < 1e20f ? f : fallback;
    private static JsonArray Vec(Vector2 v) => new(v.X, v.Y);
    private static string Color(Dictionary<string,string> values, string fallback)
    {
        if (values.Count == 0) return fallback;
        int B(string key) => (int)Math.Clamp(MathF.Round(Number(values,key,1)*255),0,255);
        return $"#{B("r"):X2}{B("g"):X2}{B("b"):X2}{B("a"):X2}";
    }
}
