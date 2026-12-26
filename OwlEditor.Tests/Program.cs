using System.IO.Compression;
using System.Security;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using OwlEditor;

Console.OutputEncoding = Encoding.UTF8;
const string assembly = "Fixture";
var testRoot = Directory.CreateTempSubdirectory("owl-export-qa-");
try
{
    UnityMigrationTests.Run(testRoot.FullName, Check);
    if (args.Contains("--unity-migration-only")) return;
    Check(ScriptLanguage.All.Length == 10 && ScriptLanguage.Default.Name == "C#", "десять языков, по умолчанию C#");
    foreach (var language in ScriptLanguage.All)
    {
        Check(ScriptLanguage.Find(language.Name) == language &&
            ScriptLanguage.ForExtension(language.Extension.ToUpperInvariant()) == language &&
            (language == ScriptLanguage.Default || !string.IsNullOrWhiteSpace(language.NewScript("Demo"))),
            "шаблон и распознавание расширения " + language.Name);
    }
    foreach (var language in ScriptLanguage.All.Skip(1))
    {
        string body = language.NewScript("Move");
        Check(ScriptLanguage.UsesFrameApi(body.Split('\n')[0]) && body.Contains("tick(") && body.Contains("jumpPressed") && body.Contains("scaleX"),
            "контракт кадра " + language.Name);
    }
    Check(!ScriptLanguage.UsesFrameApi(null) && !ScriptLanguage.UsesFrameApi("import sys"), "сохранение прежнего протокола");
    var warnings = new List<string>();
    string project = Path.Combine(testRoot.FullName, "Пробный проект");
    Directory.CreateDirectory(project);
    string csproj = Path.Combine(project, assembly + ".csproj");
    File.WriteAllText(csproj, "Пустая заглушка для тестов файловой транзакции");
    string output = Path.Combine(project, "Build", assembly);
    string archive = output + ".zip";

    Task<WindowsRelease.Result?> Build(string revision, bool zip = true, string? target = null, CancellationToken token = default) =>
        WindowsRelease.PublishAsync(project, csproj, assembly, target ?? output, zip,
            (folder, _) => Task.FromResult(WriteFixture(folder, revision)), warnings.Add, token);

    var first = await Build("v1", target: Path.Combine("Build", assembly));
    Check(first?.Output == output && first.Archive == archive && first.LegacyBackup is null
        && HasRevision(output, "v1") && File.Exists(Path.Combine(output, WindowsRelease.ReceiptName)), "первая сборка в стандартную папку");
    using (var zip = ZipFile.OpenRead(archive))
        Check(zip.GetEntry($"{assembly}/Assets/Scenes/Main.scene") is not null &&
            zip.GetEntry($"{assembly}/{WindowsRelease.ReceiptName}") is null, "верный корень ZIP, служебная квитанция не в архиве");

    string originalZip = Digest(archive);
    var noZip = await Build("v2", zip: false);
    Check(noZip?.Archive is null && HasRevision(output, "v2") && Digest(archive) == originalZip, "экспорт без ZIP оставляет предыдущий архив");
    var second = await Build("v3");
    Check(second?.Archive == archive && HasRevision(output, "v3") && Digest(archive) != originalZip, "повторная сборка заменяет свой выпуск и ZIP");

    string safeZip = Digest(archive);
    string safeReceipt = Digest(Path.Combine(output, WindowsRelease.ReceiptName));
    var compileFailed = await WindowsRelease.PublishAsync(project, csproj, assembly, output, true, (folder, _) =>
    {
        WriteFixture(folder, "partial");
        return Task.FromResult(false);
    }, warnings.Add);
    Check(compileFailed is null && HasRevision(output, "v3") && Digest(archive) == safeZip
        && Digest(Path.Combine(output, WindowsRelease.ReceiptName)) == safeReceipt, "ошибка компиляции не касается прежнего выпуска и ZIP");

    using (var stop = new CancellationTokenSource())
    {
        await Throws<OperationCanceledException>(() => WindowsRelease.PublishAsync(project, csproj, assembly, output, true,
            (folder, _) =>
            {
                WriteFixture(folder, "cancel");
                stop.Cancel();
                return Task.FromResult(false);
            }, warnings.Add, stop.Token));
    }
    Check(HasRevision(output, "v3") && Digest(archive) == safeZip, "отмена сохраняет прежний выпуск и ZIP");

    var missingScene = await Throws<InvalidDataException>(() => WindowsRelease.PublishAsync(project, csproj, assembly, output, true,
        (folder, _) => Task.FromResult(WriteFixture(folder, "bad-scene", withScene: false)), warnings.Add));
    Check(missingScene.Message.Contains("Scenes/Main.scene") && HasRevision(output, "v3") && Digest(archive) == safeZip,
        "нет стартовой сцены — не продвигаем выпуск");
    var missingLicense = await Throws<InvalidDataException>(() => WindowsRelease.PublishAsync(project, csproj, assembly, output, true,
        (folder, _) => Task.FromResult(WriteFixture(folder, "bad-license", withLicense: false)), warnings.Add));
    Check(missingLicense.Message.Contains("BRUTAL-LICENSE.txt") && HasRevision(output, "v3") && Digest(archive) == safeZip,
        "нет лицензии — не продвигаем выпуск");
    var escapingScene = await Throws<InvalidDataException>(() => WindowsRelease.PublishAsync(project, csproj, assembly, output, true,
        (folder, _) => Task.FromResult(WriteFixture(folder, "bad-scene", scenePath: "../project.owl")), warnings.Add));
    Check(escapingScene.Message.Contains("../project.owl") && HasRevision(output, "v3"), "стартовая сцена не выходит за папку Assets");

    string unrelated = Path.Combine(output, "личная заметка.txt");
    File.WriteAllText(unrelated, "keep");
    var foreignInside = await Throws<IOException>(() => Build("v4"));
    Check(foreignInside.Message.Contains("появились") && File.ReadAllText(unrelated) == "keep" && Digest(archive) == safeZip
        && HasRevision(output, "v3"), "посторонний файл рядом с EXE не заменяется");
    File.Delete(unrelated);
    string asset = Path.Combine(output, "Assets", "icon.png");
    File.WriteAllText(asset, "пользователь изменил ресурс после экспорта");
    await Throws<IOException>(() => Build("v4"));
    Check(File.ReadAllText(asset).StartsWith("пользователь") && Digest(archive) == safeZip,
        "ручная правка файла из выпуска не перезаписывается");
    File.WriteAllText(asset, "проверка наличия ресурса");

    string stray = Path.Combine(testRoot.FullName, "Чужая папка");
    Directory.CreateDirectory(stray);
    File.WriteAllText(Path.Combine(stray, assembly + ".exe"), "даже одноимённый EXE не доказывает владение");
    bool invoked = false;
    await Throws<IOException>(() => WindowsRelease.PublishAsync(project, csproj, assembly, stray, true,
        (folder, _) => { invoked = true; return Task.FromResult(WriteFixture(folder, "v4")); }, warnings.Add));
    Check(!invoked && File.ReadAllText(Path.Combine(stray, assembly + ".exe")).StartsWith("даже"), "чужая папка отклоняется до сборки");
    string strayZip = Path.Combine(project, "Build", "Другой выпуск.zip");
    File.Copy(archive, strayZip);
    await Throws<IOException>(() => Build("v4", target: strayZip[..^4]));
    Check(Digest(strayZip) == safeZip && !Directory.Exists(strayZip[..^4]), "старый непроверенный ZIP без папки не заменяется");
    await Throws<IOException>(() => Build("v4", target: project));
    await Throws<IOException>(() => Build("v4", target: Path.Combine(project, "Assets", "Выпуск")));
    if (OperatingSystem.IsWindows())
        await Throws<IOException>(() => Build("v4", target: output + " "));
    Check(HasRevision(output, "v3") && Digest(archive) == safeZip, "защита папки проекта, Assets и неоднозначных имён");

    if (OperatingSystem.IsWindows())
    {
        using (var holdZip = new FileStream(archive, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            var failedMove = await Throws<IOException>(() => Build("locked"));
            Check(failedMove.Message.Contains("предыдущий оставлен без изменений") && HasRevision(output, "v3")
                && Digest(archive) == safeZip && Digest(Path.Combine(output, WindowsRelease.ReceiptName)) == safeReceipt,
                "блокировка прежнего ZIP после продвижения папки откатывает папку и сохраняет ZIP");
        }
        Check(HasRevision(output, "v3"), "после снятия блокировки прежний выпуск доступен");
    }

    var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var allowFinish = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var owner = WindowsRelease.PublishAsync(project, csproj, assembly, output, true, async (folder, _) =>
    {
        entered.SetResult();
        await allowFinish.Task;
        return WriteFixture(folder, "parallel");
    }, warnings.Add);
    await entered.Task;
    try
    {
        var conflicting = await Throws<IOException>(() => Build("parallel-other"));
        Check(conflicting.Message.Contains("другой сборкой") && HasRevision(output, "v3"), "параллельная сборка не трогает цель");
    }
    finally { allowFinish.SetResult(); }
    Check(await owner is not null && HasRevision(output, "parallel"), "первая сборка завершилась после защиты цели");

    string legacyProject = Path.Combine(testRoot.FullName, "Прежний проект");
    string legacyTarget = Path.Combine(legacyProject, "Build", assembly);
    string legacyZip = legacyTarget + ".zip";
    WriteFixture(legacyTarget, "legacy");
    File.WriteAllText(Path.Combine(legacyTarget, "Engine.pdb"), "прежний служебный PDB");
    ZipFile.CreateFromDirectory(legacyTarget, legacyZip, CompressionLevel.Fastest, includeBaseDirectory: true);
    string legacyZipDigest = Digest(legacyZip);
    var migration = await WindowsRelease.PublishAsync(legacyProject, Path.Combine(legacyProject, assembly + ".csproj"),
        assembly, legacyTarget, true, (folder, _) => Task.FromResult(WriteFixture(folder, "migrated")), warnings.Add);
    Check(migration?.LegacyBackup is string backup && HasRevision(legacyTarget, "migrated")
        && HasRevision(Path.Combine(backup, "previous-folder"), "legacy")
        && Digest(Path.Combine(backup, "previous.zip")) == legacyZipDigest,
        "стандартный старый выпуск принимается, папка и ZIP сохраняются отдельной копией");

    // Повторно моделируем замену старого экспорта в той же папке с уже сохранённой копией.
    string retainedBackup = migration!.LegacyBackup!;
    string[] retainedStages = ReleaseExtraFolders(legacyTarget);
    string retainedZipHash = Digest(Path.Combine(retainedBackup, "previous.zip"));
    void CheckRetainedBackup() => Check(ReleaseExtraFolders(legacyTarget).SequenceEqual(retainedStages)
        && HasRevision(Path.Combine(retainedBackup, "previous-folder"), "legacy")
        && Digest(Path.Combine(retainedBackup, "previous.zip")) == retainedZipHash,
        "новых резервных папок нет, прежняя копия папки и ZIP не изменена");
    PrepareLegacy(legacyTarget, legacyZip);
    string currentLegacyZip = Digest(legacyZip);
    Task<WindowsRelease.Result?> WithoutBackup(string revision, bool withScene = true) =>
        WindowsRelease.PublishAsync(legacyProject, Path.Combine(legacyProject, assembly + ".csproj"), assembly,
            legacyTarget, true, (folder, _) => Task.FromResult(WriteFixture(folder, revision, withScene: withScene)),
            warnings.Add, keepPreviousBuild: false);

    await Throws<InvalidDataException>(() => WithoutBackup("invalid-replacement", withScene: false));
    Check(HasRevision(legacyTarget, "migrated") && Digest(legacyZip) == currentLegacyZip,
        "галочка снята: ошибка проверки после staging оставляет прежнюю папку и ZIP");
    CheckRetainedBackup();
    if (OperatingSystem.IsWindows())
    {
        using var holdZip = new FileStream(legacyZip, FileMode.Open, FileAccess.Read, FileShare.Read);
        var failedPromotion = await Throws<IOException>(() => WithoutBackup("zip-locked"));
        Check(failedPromotion.Message.Contains("предыдущий оставлен без изменений")
            && HasRevision(legacyTarget, "migrated") && Digest(legacyZip) == currentLegacyZip
            && !File.Exists(Path.Combine(legacyTarget, WindowsRelease.ReceiptName)),
            "галочка снята: отказ перемещения ZIP после установки новой папки возвращает старый выпуск целиком");
        CheckRetainedBackup();
    }

    var migrationWithoutBackup = await WithoutBackup("migrated-no-backup");
    Check(migrationWithoutBackup?.Archive == legacyZip && migrationWithoutBackup.LegacyBackup is null
        && HasRevision(legacyTarget, "migrated-no-backup") && Digest(legacyZip) != currentLegacyZip
        && File.Exists(Path.Combine(legacyTarget, WindowsRelease.ReceiptName)),
        "галочка снята: подтверждённый старый выпуск заменён без новой резервной копии");
    CheckRetainedBackup();

    Check(warnings.Count == 0 && !Directory.EnumerateDirectories(Path.GetDirectoryName(output)!, ".owl-publish-*").Any()
        && !Directory.EnumerateFiles(Path.GetDirectoryName(output)!, "*.owl-publish.lock").Any(),
        "временные папки и блокировки после тестов убраны");

    if (args is ["--smoke", var owlSdk])
        await RunEditorSmoke(testRoot.FullName, owlSdk);
}
finally
{
    // Удаляем только папку, создавшуюся специально для теста, без перехода по ссылкам.
    CleanTestDirectory(testRoot.FullName);
}

static bool WriteFixture(string folder, string revision, bool withScene = true, bool withLicense = true,
    string scenePath = "Scenes/Main.scene")
{
    Directory.CreateDirectory(Path.Combine(folder, "Assets", "Scenes"));
    Directory.CreateDirectory(Path.Combine(folder, "LICENSES"));
    File.Copy(Environment.ProcessPath!, Path.Combine(folder, "Fixture.exe"));
    foreach (var dll in new[] { "glfw3.dll", "glad.dll", "box2d.dll", "OpenAL32.dll", "stb.dll" })
        File.WriteAllText(Path.Combine(folder, dll), "проверка наличия библиотеки");
    if (withLicense)
        File.WriteAllText(Path.Combine(folder, "LICENSES", "BRUTAL-LICENSE.txt"), "тестовая лицензия");
    File.WriteAllText(Path.Combine(folder, "NOTICE.txt"), "тестовое уведомление");
    File.WriteAllText(Path.Combine(folder, "Assets", "icon.png"), "проверка наличия ресурса");
    if (withScene) File.WriteAllText(Path.Combine(folder, "Assets", "Scenes", "Main.scene"), "{}");
    File.WriteAllText(Path.Combine(folder, "revision.txt"), revision);
    File.WriteAllText(Path.Combine(folder, "project.owl"), JsonSerializer.Serialize(new
    {
        Name = "Fixture game", Company = "Owl QA", Version = "1.0.0", StartScene = scenePath, Icon = "icon.png",
    }));
    return true;
}

static async Task RunEditorSmoke(string root, string owlSdk)
{
    const string name = "PublishedFixture";
    string project = Path.Combine(root, "Изолированный релиз через редактор");
    Directory.CreateDirectory(Path.Combine(project, "Assets", "Scenes"));
    string csproj = Path.Combine(project, name + ".csproj");
    string props = SecurityElement.Escape(Path.Combine(Path.GetFullPath(owlSdk), "OwlEngine.props"))!;
    File.WriteAllText(csproj, $"""
        <Project Sdk="Microsoft.NET.Sdk">
          <PropertyGroup>
            <OutputType>WinExe</OutputType>
            <TargetFramework>net10.0</TargetFramework>
            <AssemblyName>{name}</AssemblyName>
            <Version>1.0.0</Version>
            <NuGetAudit>false</NuGetAudit>
            <DefaultItemExcludes>$(DefaultItemExcludes);Build\**</DefaultItemExcludes>
          </PropertyGroup>
          <Import Project="{props}" />
          <ItemGroup>
            <None Update="Assets\**\*" CopyToOutputDirectory="PreserveNewest" CopyToPublishDirectory="PreserveNewest" />
            <None Update="project.owl" CopyToOutputDirectory="PreserveNewest" CopyToPublishDirectory="PreserveNewest" />
          </ItemGroup>
        </Project>
        """);
    string program = Path.Combine(project, "Program.cs");
    File.WriteAllText(program, "Engine.Project.ProjectGame.Launch();");
    void SetVersion(string version) => File.WriteAllText(Path.Combine(project, "project.owl"),
        JsonSerializer.Serialize(new { Name = "QA game", Company = "Owl QA", Version = version, StartScene = "Scenes/Main.scene" }));
    SetVersion("1.0.0");
    File.WriteAllText(Path.Combine(project, "Assets", "Scenes", "Main.scene"), """
        {"format":1,"type":"scene","objects":[]}
        """);

    string target = Path.Combine(project, "Build", name), archive = target + ".zip";
    var builder = new GameBuilder();
    async Task WaitForEditorBuild()
    {
        for (int i = 0; i < 1800 && builder.IsBusy; i++)
            await Task.Delay(150);
        if (builder.IsBusy) throw new TimeoutException("Тестовая публикация заняла больше 270 секунд.");
        var messages = new List<LogEntry>();
        EditorLog.CopyTo(messages);
        foreach (var message in messages.Where(message => message.Level != LogLevel.Info))
            Console.WriteLine(message.Text);
    }

    EditorLog.Clear();
    builder.Publish(project, csproj, name, target, zip: true, openFolder: false);
    await WaitForEditorBuild();
    Check(EditorLog.ErrorCount == 0 && File.Exists(Path.Combine(target, name + ".exe")) && File.Exists(archive),
        "настоящий GameBuilder.Publish (кнопка редактора) собрал тестовый Windows-проект с SDK NightOwl");
    PrepareLegacy(target, archive);
    string originalArchive = Digest(archive);
    SetVersion("1.0.1");
    EditorLog.Clear();
    builder.Publish(project, csproj, name, target, zip: true, openFolder: false, keepPreviousBuild: true);
    await WaitForEditorBuild();
    string[] retained = ReleaseExtraFolders(target);
    Check(EditorLog.ErrorCount == 0 && retained.Length == 1 && PublishedVersion(target) == "1.0.1"
        && PublishedVersion(Path.Combine(retained[0], "previous-folder")) == "1.0.0"
        && Digest(Path.Combine(retained[0], "previous.zip")) == originalArchive,
        "настоящий GameBuilder.Publish: с галочкой предыдущий экспорт и его ZIP сохранены");

    PrepareLegacy(target, archive);
    SetVersion("1.0.2");
    EditorLog.Clear();
    builder.Publish(project, csproj, name, target, zip: true, openFolder: false, keepPreviousBuild: false);
    await WaitForEditorBuild();
    Check(EditorLog.ErrorCount == 0 && PublishedVersion(target) == "1.0.2" && ReleaseExtraFolders(target).SequenceEqual(retained)
        && Digest(Path.Combine(retained[0], "previous.zip")) == originalArchive,
        "настоящий GameBuilder.Publish: без галочки новый выпуск есть, новая резервная папка не создана");

    string previous = Digest(archive), exe = Digest(Path.Combine(target, name + ".exe"));
    File.WriteAllText(program, "invalid C sharp");
    EditorLog.Clear();
    builder.Publish(project, csproj, name, target, zip: true, openFolder: false, keepPreviousBuild: false);
    await WaitForEditorBuild();
    Check(EditorLog.ErrorCount > 0 && Digest(archive) == previous && Digest(Path.Combine(target, name + ".exe")) == exe
        && ReleaseExtraFolders(target).SequenceEqual(retained),
        "настоящая ошибка компиляции без галочки оставила EXE, ZIP и прежнюю копию побайтно прежними");
}

static string[] ReleaseExtraFolders(string target) =>
    Directory.EnumerateDirectories(Path.GetDirectoryName(target)!, ".owl-publish-*").Order(StringComparer.Ordinal).ToArray();

static void PrepareLegacy(string target, string archive)
{
    // Квитанцию убираем лишь у тестового выпуска, имитируя сборку старого редактора.
    File.Delete(Path.Combine(target, WindowsRelease.ReceiptName));
    File.Delete(archive);
    ZipFile.CreateFromDirectory(target, archive, CompressionLevel.Fastest, includeBaseDirectory: true);
}

static string? PublishedVersion(string target)
{
    using var config = JsonDocument.Parse(File.ReadAllText(Path.Combine(target, "project.owl")));
    return config.RootElement.GetProperty("Version"u8).GetString();
}

static string Digest(string file)
{
    using var data = File.OpenRead(file);
    return Convert.ToHexString(SHA256.HashData(data));
}

static bool HasRevision(string root, string text) =>
    File.Exists(Path.Combine(root, "revision.txt")) && File.ReadAllText(Path.Combine(root, "revision.txt")) == text;

static async Task<T> Throws<T>(Func<Task> run) where T : Exception
{
    try { await run(); }
    catch (T exception) { return exception; }
    throw new Exception($"Ожидалось исключение {typeof(T).Name}.");
}

static void Check(bool success, string label)
{
    if (!success) throw new Exception(label);
    Console.WriteLine("PASS " + label);
}

static void CleanTestDirectory(string directory)
{
    if (!Path.GetFileName(directory).StartsWith("owl-export-qa-", StringComparison.Ordinal) ||
        !string.Equals(Path.GetDirectoryName(directory), Path.TrimEndingDirectorySeparator(Path.GetTempPath()),
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
        throw new IOException("Недопустимый путь временных тестов.");
    void Clean(string path)
    {
        foreach (var entry in Directory.EnumerateFileSystemEntries(path).ToArray())
        {
            var kind = File.GetAttributes(entry);
            if (kind.HasFlag(FileAttributes.ReparsePoint))
                throw new IOException($"Ссылка в временном каталоге теста: {entry}");
            if (kind.HasFlag(FileAttributes.Directory)) Clean(entry);
            else File.Delete(entry);
        }
        Directory.Delete(path);
    }
    Clean(directory);
}