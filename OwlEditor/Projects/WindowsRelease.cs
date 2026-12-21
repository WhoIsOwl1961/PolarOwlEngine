using System.IO.Compression;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace OwlEditor;

/// <summary>Безопасно заменяет Windows-выпуск после сборки и проверки, не затрагивая содержимое чужих папок.</summary>
internal static class WindowsRelease
{
    internal const string ReceiptName = ".owl-release.json";
    private const string OwnerName = ".owl-stage";
    private static readonly StringComparison PathComparison = OperatingSystem.IsWindows()
        ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
    private static readonly string[] ProtectedProjectFolders = ["Assets", "Scripts", "Android", "bin", "obj", ".git", ".owl", ".vs"];
    private static readonly string[] RequiredFiles =
        ["NOTICE.txt", "LICENSES/BRUTAL-LICENSE.txt", "glfw3.dll", "glad.dll", "box2d.dll", "OpenAL32.dll", "stb.dll"];

    internal sealed record Result(string Output, string? Archive, string? LegacyBackup);
    private sealed record FileStamp(string Path, long Bytes, string Sha256);
    private sealed record Snapshot(string[] Directories, FileStamp[] Files);
    private sealed record Receipt(int Format, string ProjectKey, string AssemblyName, Snapshot Content, string? ArchiveHash);
    private sealed record ProjectInfo(string Name, string Company, string Version, string StartScene, string? Icon, string? StudioLogo);
    private sealed record Existing(bool HasOutput, bool HasArchive, bool Legacy, string? ArchiveHash);

    internal static async Task<Result?> PublishAsync(string projectDir, string csproj, string assemblyName, string output,
        bool zip, Func<string, CancellationToken, Task<bool>> build, Action<string> warning,
        CancellationToken token = default, bool keepPreviousBuild = true)
    {
        token.ThrowIfCancellationRequested();
        projectDir = Full(projectDir);
        output = Full(output, projectDir);
        string parent = Path.GetDirectoryName(output) ?? throw new IOException("Нельзя собрать игру прямо в корень диска.");
        if (ContainsPath(output, projectDir) || ProtectedProjectFolders.Any(name => ContainsPath(Path.Combine(projectDir, name), output)))
            throw new IOException("Папка выпуска не может быть папкой проекта, её родителем или частью служебных папок проекта.");
        if (string.IsNullOrWhiteSpace(assemblyName) || assemblyName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
            assemblyName is "." or ".." || assemblyName.EndsWith(' ') || assemblyName.EndsWith('.'))
            throw new IOException("В имени сборки есть недопустимые символы.");

        string leaf = Path.GetFileName(output);
        string archive = output + ".zip";
        string fullProjectFile = Full(csproj, projectDir);
        string projectKey = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            OperatingSystem.IsWindows() ? fullProjectFile.ToUpperInvariant() : fullProjectFile)));
        bool legacyLocation = string.Equals(output, Path.Combine(projectDir, "Build", assemblyName), PathComparison);

        EnsureNoLinks(parent);
        Directory.CreateDirectory(parent);
        EnsureNoLinks(parent);
        using var publishLock = Lock(parent, leaf);
        EnsureNoLinks(output);
        if (zip) EnsureNoLinks(archive);

        FileAttributes? outputKind = Attributes(output);
        if (outputKind.HasValue && !outputKind.Value.HasFlag(FileAttributes.Directory))
            throw Conflict(output, "по этому пути уже лежит файл");
        if (zip && Directory.Exists(archive))
            throw Conflict(archive, "на месте ZIP уже есть папка");
        bool nonEmpty = outputKind.HasValue && Directory.EnumerateFileSystemEntries(output).Any();
        if (nonEmpty && !legacyLocation && !File.Exists(Path.Combine(output, ReceiptName)))
            throw Conflict(output, "в непустой папке нет отметки об экспорте NightOwl");
        if (zip && !nonEmpty && File.Exists(archive))
            throw Conflict(archive, "этот архив нельзя подтвердить как предыдущий выпуск");

        var (stage, id) = CreateStage(parent);
        // Служебные файлы живут отдельно от полезной нагрузки: имя папки выпуска может быть любым.
        string payload = Path.Combine(stage, "payload");
        string stagedZip = Path.Combine(stage, "new.zip");
        string oldFolder = Path.Combine(stage, "previous-folder");
        string oldZip = Path.Combine(stage, "previous.zip");
        bool keepStage = false;
        try
        {
            Directory.CreateDirectory(payload);
            bool built = await build(payload, token);
            token.ThrowIfCancellationRequested();
            if (!built)
                return null;
            if (Attributes(Path.Combine(payload, ReceiptName)).HasValue)
                throw new IOException($"Имя {ReceiptName} зарезервировано редактором.");
            var snapshot = TakeSnapshot(payload, skipReceipt: false, token);
            var project = ValidateRelease(payload, assemblyName, requireVersion: true);

            if (zip)
            {
                CreateZip(payload, stagedZip, leaf, snapshot, token);
                VerifyZip(stagedZip, leaf, snapshot, token);
            }

            var previous = InspectExisting(output, archive, zip, legacyLocation, projectKey, assemblyName, snapshot, project, token);
            string? zipHash = zip ? HashFile(stagedZip) : previous.ArchiveHash;
            using (var receipt = new FileStream(Path.Combine(payload, ReceiptName), FileMode.CreateNew, FileAccess.Write))
                JsonSerializer.Serialize(receipt, new Receipt(1, projectKey, assemblyName, snapshot, zipHash));

            // После начала замены доводим её до конца или откатываем. Не прерываем посередине по токену.
            token.ThrowIfCancellationRequested();
            Promote(output, archive, payload, stagedZip, oldFolder, oldZip, previous, zip, stage, ref keepStage);
            // Настройка влияет только на хранение копии после успешной замены, не на откат при сбое.
            keepStage = previous.Legacy && keepPreviousBuild;
            return new Result(output, zip ? archive : null, keepStage ? stage : null);
        }
        finally
        {
            if (!keepStage)
            {
                try { CleanStage(stage, parent, id); }
                catch (Exception ex) { warning($"Не удалось убрать временную папку «{stage}»: {ex.Message}"); }
            }
        }
    }

    private static Existing InspectExisting(string output, string archive, bool zip, bool legacyLocation,
        string projectKey, string assemblyName, Snapshot pending, ProjectInfo pendingProject, CancellationToken token)
    {
        EnsureNoLinks(output);
        if (zip) EnsureNoLinks(archive);
        FileAttributes? outputKind = Attributes(output);
        FileAttributes? archiveKind = zip ? Attributes(archive) : null;
        if (archiveKind?.HasFlag(FileAttributes.Directory) == true)
            throw Conflict(archive, "на месте ZIP уже есть папка");
        bool hasArchive = archiveKind.HasValue;
        if (outputKind.HasValue && !outputKind.Value.HasFlag(FileAttributes.Directory))
            throw Conflict(output, "по этому пути уже лежит файл");
        if (!outputKind.HasValue || !Directory.EnumerateFileSystemEntries(output).Any())
        {
            if (hasArchive) throw Conflict(archive, "этот архив нельзя подтвердить как предыдущий выпуск");
            return new Existing(outputKind.HasValue, false, false, null);
        }

        string receiptPath = Path.Combine(output, ReceiptName);
        if (Attributes(receiptPath).HasValue)
        {
            EnsureNoLinks(receiptPath);
            Receipt? receipt;
            try
            {
                using var input = File.OpenRead(receiptPath);
                receipt = JsonSerializer.Deserialize<Receipt>(input);
            }
            catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
            {
                throw Conflict(output, $"не удалось прочитать отметку NightOwl: {ex.Message}");
            }
            if (receipt is not { Format: 1, Content: { } owned } || receipt.ProjectKey != projectKey ||
                !string.Equals(receipt.AssemblyName, assemblyName, PathComparison))
                throw Conflict(output, "отметка выпуска относится к другому проекту или не распознана");

            var actual = TakeSnapshot(output, skipReceipt: true, token);
            if (owned.Directories is null || owned.Files is null ||
                !actual.Directories.SequenceEqual(owned.Directories) || !actual.Files.SequenceEqual(owned.Files))
                throw Conflict(output, "в предыдущем выпуске появились, изменились или исчезли файлы");
            if (hasArchive && !string.Equals(HashFile(archive), receipt.ArchiveHash, StringComparison.Ordinal))
                throw Conflict(archive, "этот ZIP не совпадает с архивом предыдущей сборки");
            return new Existing(true, hasArchive, false, receipt.ArchiveHash);
        }

        if (!legacyLocation)
            throw Conflict(output, "в непустой папке нет отметки об экспорте NightOwl");

        // Старую стандартную сборку можно обновить один раз. Узнаём её по содержимому;
        // до завершения замены папку и ZIP держим во временной копии для отката.
        var legacy = TakeSnapshot(output, skipReceipt: false, token);
        ProjectInfo oldProject;
        try { oldProject = ValidateRelease(output, assemblyName, requireVersion: false); }
        catch (Exception ex) when (ex is IOException or JsonException or InvalidDataException or BadImageFormatException or UnauthorizedAccessException)
        {
            throw Conflict(output, $"папка не похожа на прежний выпуск NightOwl: {ex.Message}");
        }
        if (oldProject.Name != pendingProject.Name || oldProject.Company != pendingProject.Company)
            throw Conflict(output, "папка содержит выпуск другой игры");

        var known = pending.Files.Select(file => file.Path).ToHashSet(StringComparer.Ordinal);
        // Старый экспорт мог копировать эти PDB даже при отключённой отладочной информации.
        known.UnionWith(["Engine.pdb", "Engine.UnityCompat.pdb", assemblyName + ".pdb"]);
        string? extra = legacy.Files.FirstOrDefault(file => !known.Contains(file.Path))?.Path
            ?? legacy.Directories.FirstOrDefault(dir => !pending.Directories.Contains(dir, StringComparer.Ordinal));
        if (extra is not null)
            throw Conflict(output, $"неизвестный файл или папка «{extra}»");
        if (hasArchive)
        {
            try { VerifyZip(archive, Path.GetFileName(output), legacy, token); }
            catch (Exception ex) when (ex is IOException or InvalidDataException)
            {
                throw Conflict(archive, $"не подтверждён как архив старого выпуска: {ex.Message}");
            }
        }
        return new Existing(true, hasArchive, true, null);
    }

    private static ProjectInfo ValidateRelease(string folder, string assembly, bool requireVersion)
    {
        string exePath = RequireFile(folder, assembly + ".exe");
        using (var image = new PEReader(File.OpenRead(exePath)))
        {
            var headers = image.PEHeaders;
            if (headers.PEHeader is null || headers.CoffHeader.Machine != Machine.Amd64 ||
                !headers.CoffHeader.Characteristics.HasFlag(Characteristics.ExecutableImage) ||
                headers.CoffHeader.Characteristics.HasFlag(Characteristics.Dll))
                throw new InvalidDataException($"«{assembly}.exe» не является приложением Windows x64.");
        }
        foreach (var file in RequiredFiles)
            RequireFile(folder, file);

        using var json = JsonDocument.Parse(File.ReadAllText(RequireFile(folder, "project.owl")));
        var settings = json.RootElement;
        if (settings.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("project.owl должен содержать объект JSON.");
        string? StringValue(string property)
        {
            if (!settings.TryGetProperty(property, out var value)) return null;
            if (value.ValueKind is not (JsonValueKind.String or JsonValueKind.Null))
                throw new InvalidDataException($"В project.owl свойство «{property}» должно быть строкой.");
            return value.GetString();
        }

        string name = StringValue("Name") ?? "Game";
        string company = StringValue("Company") ?? "";
        string version = StringValue("Version") ?? "0.1.0";
        string scene = StringValue("StartScene") ?? "Scenes/Main.scene";
        string? icon = StringValue("Icon");
        string? logo = StringValue("StudioLogo");
        if (string.IsNullOrWhiteSpace(name) || (requireVersion && string.IsNullOrWhiteSpace(version)))
            throw new InvalidDataException("В project.owl нет названия или версии игры.");
        string assets = Path.Combine(folder, "Assets");
        using var sceneJson = JsonDocument.Parse(File.ReadAllText(RequireFile(assets, scene)));
        if (sceneJson.RootElement.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException($"Стартовая сцена «{scene}» должна содержать объект JSON.");
        if (!string.IsNullOrWhiteSpace(icon)) RequireFile(assets, icon);
        if (!string.IsNullOrWhiteSpace(logo)) RequireFile(assets, logo);
        return new ProjectInfo(name, company, version, scene, icon, logo);
    }

    private static string RequireFile(string folder, string relative)
    {
        if (string.IsNullOrWhiteSpace(relative) || Path.IsPathRooted(relative))
            throw new InvalidDataException($"Некорректный путь к файлу выпуска: «{relative}».");
        string path = Path.GetFullPath(relative, folder);
        if (string.Equals(path, folder, PathComparison) || !ContainsPath(folder, path) ||
            !File.Exists(path) || new FileInfo(path).Length == 0)
            throw new InvalidDataException($"В выпуске нет файла «{relative}» или он пуст.");
        return path;
    }

    private static Snapshot TakeSnapshot(string root, bool skipReceipt, CancellationToken token)
    {
        EnsureNoLinks(root);
        var dirs = new List<string>();
        var files = new List<FileStamp>();
        var pending = new Stack<string>();
        pending.Push(root);
        while (pending.TryPop(out string? folder))
        {
            foreach (var path in Directory.EnumerateFileSystemEntries(folder))
            {
                token.ThrowIfCancellationRequested();
                var attributes = File.GetAttributes(path);
                if (attributes.HasFlag(FileAttributes.ReparsePoint))
                    throw new IOException($"Ссылка или точка подключения в выпуске: «{path}». Выбери папку без ссылок.");
                string relative = Path.GetRelativePath(root, path).Replace(Path.DirectorySeparatorChar, '/');
                if (skipReceipt && relative == ReceiptName) continue;
                if (attributes.HasFlag(FileAttributes.Directory))
                {
                    dirs.Add(relative);
                    pending.Push(path);
                }
                else
                {
                    files.Add(new FileStamp(relative, new FileInfo(path).Length, HashFile(path)));
                }
            }
        }
        return new Snapshot(dirs.Order(StringComparer.Ordinal).ToArray(),
            files.OrderBy(file => file.Path, StringComparer.Ordinal).ToArray());
    }

    private static void CreateZip(string folder, string archive, string leaf, Snapshot content, CancellationToken token)
    {
        using var stream = new FileStream(archive, FileMode.CreateNew, FileAccess.ReadWrite);
        using var zip = new ZipArchive(stream, ZipArchiveMode.Create);
        foreach (var dir in content.Directories)
        {
            token.ThrowIfCancellationRequested();
            zip.CreateEntry(leaf + "/" + dir + "/");
        }
        foreach (var file in content.Files)
        {
            token.ThrowIfCancellationRequested();
            zip.CreateEntryFromFile(Path.Combine(folder, file.Path), leaf + "/" + file.Path, CompressionLevel.Optimal);
        }
    }

    private static void VerifyZip(string archive, string leaf, Snapshot content, CancellationToken token)
    {
        using var zip = ZipFile.OpenRead(archive);
        var expected = content.Files.ToDictionary(file => leaf + "/" + file.Path, StringComparer.Ordinal);
        var directories = content.Directories.Select(dir => leaf + "/" + dir + "/").ToHashSet(StringComparer.Ordinal);
        directories.Add(leaf + "/");
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in zip.Entries)
        {
            token.ThrowIfCancellationRequested();
            string name = entry.FullName.Replace('\\', '/');
            if (!seen.Add(name)) throw new InvalidDataException($"Повторная запись «{name}» в ZIP.");
            if (name.EndsWith('/') && directories.Contains(name) && entry.Length == 0) continue;
            if (!expected.Remove(name, out var file) || entry.Length != file.Bytes)
                throw new InvalidDataException($"Неверная запись «{name}» в ZIP.");
            using var data = entry.Open();
            if (Convert.ToHexString(SHA256.HashData(data)) != file.Sha256)
                throw new InvalidDataException($"Неверное содержимое «{name}» в ZIP.");
        }
        if (expected.Count != 0)
            throw new InvalidDataException("В ZIP есть не все файлы выпуска.");
    }

    private static void Promote(string output, string archive, string payload, string stagedZip, string oldFolder,
        string oldZip, Existing previous, bool zip, string stage, ref bool keepStage)
    {
        bool movedFolder = false, movedZip = false, installed = false;
        try
        {
            if (previous.HasOutput)
            {
                Directory.Move(output, oldFolder);
                movedFolder = true;
            }
            Directory.Move(payload, output);
            installed = true;
            if (zip)
            {
                if (previous.HasArchive)
                {
                    File.Move(archive, oldZip);
                    movedZip = true;
                }
                File.Move(stagedZip, archive);
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            var rollback = new List<string>();
            void TryRestore(Action action)
            {
                try { action(); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                {
                    rollback.Add(error.Message);
                }
            }

            // Не удаляем и не затираем цель: если за это время появился чужой файл,
            // оставляем предыдущий выпуск в проверяемой папке восстановления.
            if (movedZip) TryRestore(() => File.Move(oldZip, archive));
            if (installed) TryRestore(() => Directory.Move(output, payload));
            if (movedFolder) TryRestore(() => Directory.Move(oldFolder, output));
            if (rollback.Count != 0)
            {
                keepStage = true;
                throw new IOException($"Не удалось полностью вернуть выпуск. Копии сохранены в «{stage}». " +
                    string.Join("; ", rollback) + " Причина: " + exception.Message, exception);
            }
            throw new IOException("Не удалось заменить выпуск; предыдущий оставлен без изменений. " +
                "Если игра или ZIP открыты, закрой их и повтори. Причина: " + exception.Message, exception);
        }
    }

    private static FileStream Lock(string parent, string leaf)
    {
        try
        {
            return new FileStream(Path.Combine(parent, "." + leaf + ".owl-publish.lock"), FileMode.CreateNew,
                FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose);
        }
        catch (IOException ex)
        {
            throw new IOException("Папка выпуска занята другой сборкой или недоступна для записи. Выбери другую папку или повтори позже.", ex);
        }
    }

    private static (string Path, string Id) CreateStage(string parent)
    {
        string id = Guid.NewGuid().ToString("N");
        string path = Path.Combine(parent, ".owl-publish-" + id);
        if (Attributes(path).HasValue)
            throw new IOException("Не удалось выбрать отдельную временную папку сборки.");
        Directory.CreateDirectory(path);
        using var marker = new StreamWriter(new FileStream(Path.Combine(path, OwnerName), FileMode.CreateNew, FileAccess.Write));
        marker.Write(id);
        return (path, id);
    }

    private static void CleanStage(string stage, string parent, string id)
    {
        if (!string.Equals(stage, Path.Combine(parent, ".owl-publish-" + id), PathComparison))
            throw new IOException("Нельзя подтвердить адрес временной папки.");
        EnsureNoLinks(stage);
        string marker = Path.Combine(stage, OwnerName);
        EnsureNoLinks(marker);
        if (!File.Exists(marker) || File.ReadAllText(marker) != id)
            throw new IOException("Нельзя подтвердить принадлежность временной папки.");
        // Удаляем по одному, не заходим в точки подключения и ссылки.
        void DeleteContents(string folder)
        {
            foreach (string path in Directory.EnumerateFileSystemEntries(folder))
            {
                if (string.Equals(path, marker, PathComparison)) continue;
                var attributes = File.GetAttributes(path);
                if (attributes.HasFlag(FileAttributes.ReparsePoint))
                    throw new IOException($"Временная папка содержит ссылку «{path}».");
                if (attributes.HasFlag(FileAttributes.Directory))
                {
                    DeleteContents(path);
                    Directory.Delete(path);
                }
                else
                {
                    File.Delete(path);
                }
            }
        }
        DeleteContents(stage);
        File.Delete(marker);
        Directory.Delete(stage);
    }

    private static IOException Conflict(string path, string reason) =>
        new($"Не заменяю «{path}»: {reason}. Выбери новый путь выпуска или сначала перенеси эти файлы вручную.");

    private static string Full(string path, string? basePath = null)
    {
        if (OperatingSystem.IsWindows())
        {
            // Win32 может отбросить точку или пробел при нормализации, оставив другой каталог.
            string windowsPath = path.Replace(Path.AltDirectorySeparatorChar, Path.DirectorySeparatorChar);
            if (windowsPath.StartsWith(@"\\?\", StringComparison.Ordinal) || windowsPath.StartsWith(@"\\.\", StringComparison.Ordinal))
                throw new IOException("Для выпуска укажи обычный путь Windows, а не путь устройства.");
            if (Path.IsPathRooted(windowsPath) && !Path.IsPathFullyQualified(windowsPath))
                throw new IOException("Укажи полный путь Windows либо путь относительно проекта.");
            string relative = windowsPath[(Path.GetPathRoot(windowsPath)?.Length ?? 0)..];
            if (relative.Split(Path.DirectorySeparatorChar).Any(part =>
                part is not ("." or "..") && (part.EndsWith('.') || part.EndsWith(' '))))
                throw new IOException("Имена папок выпуска не могут оканчиваться точкой или пробелом.");
        }
        return Path.TrimEndingDirectorySeparator(basePath is null ? Path.GetFullPath(path) : Path.GetFullPath(path, basePath));
    }

    private static bool ContainsPath(string folder, string path) =>
        string.Equals(folder, path, PathComparison) ||
        path.StartsWith(Path.EndsInDirectorySeparator(folder) ? folder : folder + Path.DirectorySeparatorChar, PathComparison);

    private static FileAttributes? Attributes(string path)
    {
        try { return File.GetAttributes(path); }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
    }

    private static void EnsureNoLinks(string path)
    {
        for (string? item = path; item is not null; item = Path.GetDirectoryName(item))
            if (Attributes(item)?.HasFlag(FileAttributes.ReparsePoint) == true)
                throw new IOException($"Нельзя публиковать через ссылку или точку подключения «{item}». Выбери обычную папку.");
    }

    private static string HashFile(string path)
    {
        using var file = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(file));
    }
}