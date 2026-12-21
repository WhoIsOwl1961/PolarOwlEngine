using System.Diagnostics;

namespace OwlEditor;

/// <summary>
/// Сборка готовой игры: dotnet publish (Release, win-x64, .NET внутри — игроку ничего ставить не нужно),
/// одним файлом: управляемые библиотеки и .NET зашиты в .exe, рядом остаются только нативные .dll
/// (окно, звук, физика), Assets, project.owl, NOTICE.txt и LICENSES — .exe легко найти.
/// проверка лицензий рядом с .exe и zip-архив для раздачи. Всё — в фоне.
/// </summary>
internal sealed class GameBuilder
{
    private Task? _task;

    public void BuildAndroid(string projectDir)
    {
        if (IsBusy) return;
        _task = Task.Run(async () =>
        {
            try
            {
                string apk = await AndroidPackage(projectDir);
                EditorLog.Info("Android APK (Debug): " + apk);
                Shell.Open(Path.GetDirectoryName(apk)!);
            }
            catch (Exception e) { EditorLog.Error("Android: " + e.Message); }
        });
    }

    internal static async Task<string> AndroidPackage(string projectDir)
    {
        EditorLog.Info("Собираю Android APK…");
        string source = Path.Combine(projectDir,"Android");
        // AAPT2 on Windows fails on Cyrillic paths. Keep original project and output names.
        var temp = Directory.CreateTempSubdirectory("OwlDroid-");
        try
        {
            string Stage(string path) => Path.Combine(temp.FullName,path);
            void Copy(string relative)
            {
                string dest = Stage(relative);
                Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                File.Copy(Path.Combine(projectDir,relative),dest);
            }
            void CopySource(string folder)
            {
                foreach (var file in Directory.EnumerateFiles(folder))
                    Copy(Path.GetRelativePath(projectDir,file));
                foreach (var sub in Directory.EnumerateDirectories(folder))
                {
                    if (Path.GetFileName(sub) is "bin" or "obj" or ".vs" ||
                        File.GetAttributes(sub).HasFlag(FileAttributes.ReparsePoint)) continue;
                    CopySource(sub);
                }
            }
            CopySource(source);
            Copy("Scripts/MobileState.cs");
            Copy("Assets/Scenes/Main.scene");
            string log = Path.Combine(source,"obj","owl-android.log");
            var result = await DotnetRunner.RunAsync(
                ["build","Mobile.csproj","-t:SignAndroidPackage","-c","Debug","-m:1","--disable-build-servers","-p:NuGetAudit=false"],
                Stage("Android"),log);
            if (!result.Success)
                throw new InvalidOperationException("Проверь .NET Android, Android SDK и JDK. Журнал: " + log);
            string output = Stage("Android/bin/Debug/net10.0-android");
            string apk = Directory.EnumerateFiles(output,"*-Signed.apk").Single();
            string target = Directory.CreateDirectory(Path.Combine(projectDir,"Build","Android")).FullName;
            string dest = Path.Combine(target,Path.GetFileName(apk));
            File.Copy(apk,dest,true);
            return dest;
        }
        finally
        {
            try { temp.Delete(true); }
            catch (IOException e) { EditorLog.Warning(e.Message); }
        }
    }

    public bool IsBusy => _task is { IsCompleted: false };

    /// <summary>Собрать и проверить новый выпуск, затем безопасно заменить предыдущий.</summary>
    public void Publish(string projectDir, string csproj, string assemblyName, string output, bool zip, bool openFolder,
        CancellationToken token = default, bool keepPreviousBuild = true)
    {
        if (IsBusy)
            return;
        _task = Task.Run(async () =>
        {
            EditorLog.Info($"Сборка игры в {output}…");
            try
            {
                DotnetResult? build = null;
                var release = await WindowsRelease.PublishAsync(projectDir, csproj, assemblyName, output, zip,
                    async (stage, cancellation) =>
                    {
                        build = await DotnetRunner.RunAsync(
                            ["publish", csproj, "-c", "Release", "-r", "win-x64", "--self-contained", "true",
                             "-p:DebugType=none", "-p:PublishSingleFile=true", "-p:IncludeNativeLibrariesForSelfExtract=false",
                             "-p:GenerateDocumentationFile=false", "-p:AllowedReferenceRelatedFileExtensions=.pdb", "-o", stage],
                            projectDir, Path.Combine(projectDir, "obj", "owl-publish.log"), cancellation);
                        return build.Success;
                    }, EditorLog.Warning, token, keepPreviousBuild);
                if (release is null)
                {
                    EditorLog.Error("Игра не собралась — предыдущий выпуск не изменён. Ошибки выше.");
                    return;
                }
                EditorLog.Info($"Игра собрана за {build!.Duration.TotalSeconds:0} с: {Path.Combine(release.Output, assemblyName + ".exe")}");
                if (release.Archive is { } archive)
                    EditorLog.Info("Архив для раздачи: " + archive);
                if (release.LegacyBackup is { } backup)
                    EditorLog.Info("Предыдущий выпуск без отметки NightOwl сохранён в: " + backup);
                if (openFolder)
                    Shell.Open(release.Output);
            }
            catch (OperationCanceledException)
            {
                EditorLog.Warning("Сборка отменена, предыдущий выпуск не изменён.");
            }
            catch (Exception exception)
            {
                EditorLog.Error("Публикация игры: " + exception.Message);
            }
        });
    }

    /// <summary>Собрать отладочную версию и запустить её отдельным окном (с заставками и полным экраном, как у игрока).</summary>
    public void RunStandalone(string projectDir, string csproj, string assemblyName)
    {
        if (IsBusy)
            return;
        _task = Task.Run(async () =>
        {
            EditorLog.Info("Собираю игру для запуска отдельным окном…");
            var result = await DotnetRunner.RunAsync(["build", csproj, "-c", "Debug", "-v:minimal"],
                projectDir, Path.Combine(projectDir, "obj", "owl-run.log"));
            if (!result.Success)
            {
                EditorLog.Error("Игра не собралась — ошибки выше.");
                return;
            }
            string folder = Path.Combine(projectDir, "bin", "Debug", "net10.0");
            string exe = Path.Combine(folder, assemblyName + ".exe");
            if (!File.Exists(exe))
            {
                EditorLog.Error("Не найден " + exe);
                return;
            }
            try
            {
                Process.Start(new ProcessStartInfo(exe) { WorkingDirectory = folder, UseShellExecute = true });
                EditorLog.Info("Игра запущена отдельным окном.");
            }
            catch (Exception exception)
            {
                EditorLog.Error("Не удалось запустить игру: " + exception.Message);
            }
        });
    }
}
