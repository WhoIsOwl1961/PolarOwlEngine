using System.Security;
using System.Text;
using Engine.Project;
using Engine.Serialization;

namespace OwlEditor;

/* Что указал человек в окне «Новый проект». */
internal sealed record NewProjectRequest(string Name, string Location, string Company, ProjectTemplate Template, int Width, int Height, bool PixelArt, string ScriptLanguage = "C#");

/*
 * Создание проекта игры: папка с .csproj и .sln (открывается в Visual Studio), project.owl,
 * Program.cs, папка Scripts со скриптами шаблона и Assets со стартовой сценой.
 */
internal static class ProjectCreator
{
    /* Имя папки из названия игры (без запрещённых в Windows символов). */
    public static string ToFolderName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        string cleaned = new(name.Trim().Select(c => invalid.Contains(c) ? '_' : c).ToArray());
        cleaned = cleaned.Trim().TrimEnd('.');
        return cleaned.Length == 0 ? "Game" : cleaned;
    }

    /*
     * Имя для кода (сборка, пространство имён): латиница и цифры. «Моя игра» → MoyaIgra.
     */
    public static string ToCodeName(string name)
    {
        var result = new StringBuilder();
        bool upper = true;
        foreach (char c in name)
        {
            string piece = Transliterate(c);
            if (piece.Length == 0)
            {
                upper = true;
                continue;
            }
            foreach (char p in piece)
            {
                if (!char.IsAsciiLetterOrDigit(p))
                {
                    upper = true;
                    continue;
                }
                result.Append(upper ? char.ToUpperInvariant(p) : p);
                upper = false;
            }
        }
        string code = result.ToString();
        if (code.Length == 0)
            return "Game";
        if (char.IsAsciiDigit(code[0]))
            code = "Game" + code;
        return code;
    }

    /* Проверить запрос: null — всё хорошо, иначе текст ошибки. */
    public static string? Validate(NewProjectRequest request)
    {
        if (!ScriptLanguage.All.Any(language => language.Name == request.ScriptLanguage))
            return "Неизвестный язык программирования.";
        if (request.Template.Id.StartsWith("android-") && request.ScriptLanguage != "C#")
            return "Шаблоны Android используют C#.";
        if (string.IsNullOrWhiteSpace(request.Name))
            return "Впиши название игры.";
        if (string.IsNullOrWhiteSpace(request.Location))
            return "Выбери папку, где создать проект.";
        if (!Path.IsPathFullyQualified(request.Location))
            return "Путь к папке должен быть полным, например C:\\Games.";
        string folder = Path.Combine(request.Location, ToFolderName(request.Name));
        if (Directory.Exists(folder) && Directory.EnumerateFileSystemEntries(folder).Any())
            return $"Папка «{folder}» уже есть и в ней что-то лежит. Выбери другое название или место.";
        if (!File.Exists(ProjectFiles.EnginePropsPath))
            return "Рядом с редактором нет OwlEngine.props — пересобери OwlEditor в Visual Studio.";
        return null;
    }

    /* Создать проект. Возвращает папку проекта. */
    public static string Create(NewProjectRequest request)
    {
        string folder = Path.Combine(request.Location, ToFolderName(request.Name));
        var language = ScriptLanguage.Find(request.ScriptLanguage);
        if (request.Template.Id.StartsWith("android-") && language != ScriptLanguage.Default)
            throw new ArgumentException("Для Android требуется C#.");
        string code = ToCodeName(request.Name);
        Directory.CreateDirectory(folder);
        Directory.CreateDirectory(Path.Combine(folder, "Assets", "Scenes"));
        Directory.CreateDirectory(Path.Combine(folder, "Assets", "Sprites"));
        Directory.CreateDirectory(Path.Combine(folder, "Assets", "Sounds"));
        Directory.CreateDirectory(Path.Combine(folder, "Assets", "Prefabs"));
        Directory.CreateDirectory(Path.Combine(folder, "Scripts"));

        // Значок: сова редактора (поменяй на свой — Assets/icon.png и icon.ico).
        string owl = Path.Combine(AppContext.BaseDirectory, "Resources", "PolarOwl.png");
        bool hasIcon = File.Exists(owl);
        if (hasIcon)
        {
            File.Copy(owl, Path.Combine(folder, "Assets", "icon.png"), overwrite: true);
            string icon = Path.Combine(AppContext.BaseDirectory, "PolarOwl.ico");
            if (File.Exists(icon)) File.Copy(icon, Path.Combine(folder, "icon.ico"));
        }

        var settings = new ProjectSettings
        {
            Name = request.Name.Trim(),
            Company = request.Company.Trim(),
            Width = request.Width,
            Height = request.Height,
            PixelArt = request.PixelArt,
            Icon = hasIcon ? "icon.png" : null,
            StudioName = string.IsNullOrWhiteSpace(request.Company) ? null : request.Company.Trim(),
            Template = request.Template.Id,
            ScriptLanguage = language.Name,
        };
        settings.Save(Path.Combine(folder, ProjectSettings.FileName));

        Write(Path.Combine(folder, code + ".csproj"), Csproj(code, settings, File.Exists(Path.Combine(folder, "icon.ico"))));
        Write(Path.Combine(folder, code + ".sln"), Solution(code));
        Write(Path.Combine(folder, "Program.cs"), ProgramCs());
        Write(Path.Combine(folder, ".gitignore"), "bin/\nobj/\nBuild/\n.vs/\n.owl/\n*.user\nbuild-errors.txt\n");
        ProjectFiles.EnsureBuildScripts(folder);

        foreach (var (file, text) in request.Template.Scripts(code))
        {
            string name = Path.GetFileNameWithoutExtension(file);
            Write(Path.Combine(folder, "Scripts", name + language.Extension),
                language == ScriptLanguage.Default ? text : language.NewScript(name));
        }

        if (settings.Template is "android-app" or "android-game")
            MobileTemplates.WriteProject(folder, settings);
        var scene = request.Template.Scene(code);
        Write(Path.Combine(folder, "Assets", "Scenes", "Main.scene"), SceneSerializer.ToJson(scene));

        EditorLog.Info($"Проект «{settings.Name}» создан: {folder}");
        return folder;
    }

    private static void Write(string path, string text) =>
        File.WriteAllText(path, text.Replace("\r\n", "\n").Replace("\n", "\r\n"), new UTF8Encoding(encoderShouldEmitUTF8Identifier: !path.EndsWith(".go") && !path.EndsWith(".lua") && !path.EndsWith(".java")));

    private static string Csproj(string code, ProjectSettings settings, bool hasIcon) => $"""
        <Project Sdk="Microsoft.NET.Sdk">

          <PropertyGroup>
            <OutputType>Exe</OutputType>
            <!-- В выпущенной игре (Release) — без чёрного окна консоли. -->
            <OutputType Condition="'$(Configuration)' == 'Release'">WinExe</OutputType>
            <TargetFramework>net10.0</TargetFramework>
            <Nullable>enable</Nullable>
            <ImplicitUsings>enable</ImplicitUsings>
            <LangVersion>latest</LangVersion>
            <RootNamespace>{code}</RootNamespace>
            <AssemblyName>{code}</AssemblyName>
            <Product>{SecurityElement.Escape(settings.Name)}</Product>
            <Company>{SecurityElement.Escape(settings.Company)}</Company>
            <Version>{settings.Version}</Version>{(hasIcon ? "\n    <ApplicationIcon>icon.ico</ApplicationIcon>" : "")}
            <!-- true — перенос игры с Unity: скрипты на UnityEngine (MonoBehaviour, Vector3, Time...). См. README движка. -->
            <OwlUnityCompat>false</OwlUnityCompat>
            <!-- Готовые сборки и данные редактора — не часть проекта. -->
            <DefaultItemExcludes>$(DefaultItemExcludes);Build\**;.owl\**;Android\**</DefaultItemExcludes>
          </PropertyGroup>

          <!-- Движок Polar Owl Engine. Путь редактор обновляет сам при открытии проекта. -->
          <Import Project="{SecurityElement.Escape(ProjectFiles.EnginePropsPath)}" />

          {(settings.ScriptLanguage == "C#" ? "" : """<Import Project="$(OwlEngineDir)OwlScripts.targets" />""")}

          <!-- Ресурсы и настройки игры — рядом с .exe. -->
          <ItemGroup>
            <None Update="Assets\**\*" CopyToOutputDirectory="PreserveNewest" CopyToPublishDirectory="PreserveNewest" />
            <None Update="{ProjectSettings.FileName}" CopyToOutputDirectory="PreserveNewest" CopyToPublishDirectory="PreserveNewest" />
          </ItemGroup>

        </Project>

        """;

    private static string Solution(string code)
    {
        string project = "{" + Guid.NewGuid().ToString().ToUpperInvariant() + "}";
        return $$"""
            Microsoft Visual Studio Solution File, Format Version 12.00
            # Visual Studio Version 17
            VisualStudioVersion = 17.0.31903.59
            MinimumVisualStudioVersion = 10.0.40219.1
            Project("{9A19103F-16F7-4668-BE54-9A1E7A4F7556}") = "{{code}}", "{{code}}.csproj", "{{project}}"
            EndProject
            Global
            	GlobalSection(SolutionConfigurationPlatforms) = preSolution
            		Debug|Any CPU = Debug|Any CPU
            		Release|Any CPU = Release|Any CPU
            	EndGlobalSection
            	GlobalSection(ProjectConfigurationPlatforms) = postSolution
            		{{project}}.Debug|Any CPU.ActiveCfg = Debug|Any CPU
            		{{project}}.Debug|Any CPU.Build.0 = Debug|Any CPU
            		{{project}}.Release|Any CPU.ActiveCfg = Release|Any CPU
            		{{project}}.Release|Any CPU.Build.0 = Release|Any CPU
            	EndGlobalSection
            	GlobalSection(SolutionProperties) = preSolution
            		HideSolutionNode = FALSE
            	EndGlobalSection
            EndGlobal

            """;
    }

    private static string ProgramCs() => """
        using Engine.Project;

        // Точка входа игры. Окно, разрешение и первая сцена — в project.owl
        // (в редакторе: Проект → Настройки). Логика игры — в компонентах из папки Scripts.
        ProjectGame.Launch();

        """;

    private static string Transliterate(char c)
    {
        char lower = char.ToLowerInvariant(c);
        string mapped = lower switch
        {
            'а' => "a", 'б' => "b", 'в' => "v", 'г' => "g", 'д' => "d", 'е' => "e", 'ё' => "yo", 'ж' => "zh",
            'з' => "z", 'и' => "i", 'й' => "y", 'к' => "k", 'л' => "l", 'м' => "m", 'н' => "n", 'о' => "o",
            'п' => "p", 'р' => "r", 'с' => "s", 'т' => "t", 'у' => "u", 'ф' => "f", 'х' => "kh", 'ц' => "ts",
            'ч' => "ch", 'ш' => "sh", 'щ' => "shch", 'ъ' => "", 'ы' => "y", 'ь' => "", 'э' => "e", 'ю' => "yu",
            'я' => "ya",
            _ => char.IsAsciiLetterOrDigit(c) ? c.ToString() : "",
        };
        if (mapped.Length > 0 && char.IsUpper(c))
            mapped = char.ToUpperInvariant(mapped[0]) + mapped[1..];
        return mapped;
    }
}
