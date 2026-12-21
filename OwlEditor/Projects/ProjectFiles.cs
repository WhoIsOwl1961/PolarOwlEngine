using System.Security;
using System.Text.RegularExpressions;

namespace OwlEditor;

/// <summary>Работа с файлами проекта игры: .csproj, путь к движку, сведения о программе.</summary>
internal static partial class ProjectFiles
{
    /// <summary>Файл подключения движка рядом с редактором.</summary>
    public static string EnginePropsPath => Path.Combine(AppContext.BaseDirectory, "OwlEngine.props");

    /// <summary>Это папка проекта (есть project.owl или .csproj)?</summary>
    public static bool IsProjectFolder(string folder) =>
        Directory.Exists(folder)
        && (File.Exists(Path.Combine(folder, Engine.Project.ProjectSettings.FileName))
            || Directory.EnumerateFiles(folder, "*.csproj").Any());

    /// <summary>.csproj проекта (первый в папке) или null.</summary>
    public static string? FindCsproj(string folder) =>
        Directory.Exists(folder) ? Directory.EnumerateFiles(folder, "*.csproj").OrderBy(f => f).FirstOrDefault() : null;

    /// <summary>Имя сборки: из AssemblyName в .csproj, иначе по имени файла.</summary>
    public static string GetAssemblyName(string csproj)
    {
        try
        {
            var match = AssemblyNameTag().Match(File.ReadAllText(csproj));
            if (match.Success && match.Groups[1].Value.Trim().Length > 0)
                return match.Groups[1].Value.Trim();
        }
        catch (Exception)
        {
        }
        return Path.GetFileNameWithoutExtension(csproj);
    }

    /// <summary>
    /// Проект ссылается на OwlEngine.props этого редактора. Если редактор переехал
    /// (или собран в Release вместо Debug) — путь в .csproj исправляется.
    /// </summary>
    public static void EnsureEngineImport(string csproj)
    {
        try
        {
            string text = File.ReadAllText(csproj);
            string wanted = EnginePropsPath;
            var match = OwlImport().Match(text);
            string updated;
            if (match.Success)
            {
                if (string.Equals(match.Groups[1].Value, wanted, StringComparison.OrdinalIgnoreCase))
                    return;
                updated = text.Replace(match.Value, $"<Import Project=\"{SecurityElement.Escape(wanted)}\" />");
            }
            else
            {
                // Проект без движка (сделан вручную) — подключаем перед закрывающим тегом.
                int end = text.LastIndexOf("</Project>", StringComparison.Ordinal);
                if (end < 0)
                    return;
                updated = text[..end] + $"  <Import Project=\"{SecurityElement.Escape(wanted)}\" />\r\n\r\n" + text[end..];
            }
            File.WriteAllText(csproj, updated);
            EditorLog.Info("Путь к движку в проекте обновлён: " + wanted);
        }
        catch (Exception exception)
        {
            EditorLog.Warning("Не удалось обновить путь к движку в .csproj: " + exception.Message);
        }
    }

    /// <summary>
    /// Сборка из командной строки: build.cmd и build.ps1 в папке проекта (ошибки — в build-errors.txt).
    /// build.ps1 обновляется, если в редакторе новая версия.
    /// </summary>
    public static void EnsureBuildScripts(string projectFolder)
    {
        try
        {
            string source = Path.Combine(AppContext.BaseDirectory, "owl-build.ps1");
            if (File.Exists(source))
            {
                string target = Path.Combine(projectFolder, "build.ps1");
                byte[] wanted = File.ReadAllBytes(source);
                if (!File.Exists(target) || !File.ReadAllBytes(target).AsSpan().SequenceEqual(wanted))
                    File.WriteAllBytes(target, wanted);
            }
            string cmd = Path.Combine(projectFolder, "build.cmd");
            if (!File.Exists(cmd))
            {
                // Только ASCII и без BOM: cmd.exe читает файл в кодировке консоли.
                File.WriteAllText(cmd,
                    "@echo off\r\n" +
                    "rem Build the game: dotnet build, errors go to build-errors.txt next to the .csproj.\r\n" +
                    "rem Usage: build.cmd   or   build.cmd -Configuration Release\r\n" +
                    "powershell -NoProfile -ExecutionPolicy Bypass -File \"%~dp0build.ps1\" -Project \"%~dp0.\" %*\r\n" +
                    "exit /b %ERRORLEVEL%\r\n",
                    System.Text.Encoding.ASCII);
            }
        }
        catch (Exception exception)
        {
            EditorLog.Warning("Не удалось записать build.cmd / build.ps1: " + exception.Message);
        }
    }

    /// <summary>Название, студия и версия — в свойства .exe (Product, Company, Version в .csproj).</summary>
    public static void UpdateProductInfo(string csproj, string product, string company, string version)
    {
        try
        {
            string text = File.ReadAllText(csproj);
            string updated = SetTag(text, "Product", product);
            updated = SetTag(updated, "Company", company);
            updated = SetTag(updated, "Version", version);
            if (updated != text)
                File.WriteAllText(csproj, updated);
        }
        catch (Exception exception)
        {
            EditorLog.Warning("Не удалось обновить сведения о программе в .csproj: " + exception.Message);
        }
    }

    private static string SetTag(string text, string tag, string value)
    {
        var regex = new Regex($"<{tag}>[^<]*</{tag}>");
        string replacement = $"<{tag}>{SecurityElement.Escape(value)}</{tag}>";
        return regex.IsMatch(text) ? regex.Replace(text, replacement.Replace("$", "$$"), 1) : text;
    }

    [GeneratedRegex(@"<AssemblyName>([^<]*)</AssemblyName>")]
    private static partial Regex AssemblyNameTag();

    [GeneratedRegex(@"<Import\s+Project=""([^""]*OwlEngine\.props)""\s*/>", RegexOptions.IgnoreCase)]
    private static partial Regex OwlImport();
}
