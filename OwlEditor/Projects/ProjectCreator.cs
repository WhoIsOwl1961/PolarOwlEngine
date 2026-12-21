using System.Security;
using System.Text;
using Engine.Project;
using Engine.Serialization;

namespace OwlEditor;

/// <summary>Что указал человек в окне «Новый проект».</summary>
internal sealed record NewProjectRequest(string Name, string Location, string Company, ProjectTemplate Template, int Width, int Height, bool PixelArt);

/// <summary>
/// Создание проекта игры: папка с .csproj и .sln (открывается в Visual Studio), project.owl,
/// Program.cs, папка Scripts со скриптами шаблона и Assets со стартовой сценой.
/// </summary>
internal static class ProjectCreator
{
    /// <summary>Имя папки из названия игры (без запрещённых в Windows символов).</summary>
    public static string ToFolderName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        string cleaned = new(name.Trim().Select(c => invalid.Contains(c) ? '_' : c).ToArray());
        cleaned = cleaned.Trim().TrimEnd('.');
        return cleaned.Length == 0 ? "Game" : cleaned;
    }

    /// <summary>
    /// Имя для кода (сборка, пространство имён): латиница и цифры. «Моя игра» → MoyaIgra.
    /// </summary>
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

    /// <summary>Проверить запрос: null — всё хорошо, иначе текст ошибки.</summary>
    public static string? Validate(NewProjectRequest request)
    {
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

    /// <summary>Создать проект. Возвращает папку проекта.</summary>
    public static string Create(NewProjectRequest request)
    {
        string folder = Path.Combine(request.Location, ToFolderName(request.Name));
        string code = ToCodeName(request.Name);
        Directory.CreateDirectory(folder);
        Directory.CreateDirectory(Path.Combine(folder, "Assets", "Scenes"));
        Directory.CreateDirectory(Path.Combine(folder, "Assets", "Sprites"));
        Directory.CreateDirectory(Path.Combine(folder, "Assets", "Sounds"));
        Directory.CreateDirectory(Path.Combine(folder, "Assets", "Prefabs"));
        Directory.CreateDirectory(Path.Combine(folder, "Scripts"));

        // Значок: сова редактора (поменяй на свой — Assets/icon.png и icon.ico).
        string owl = Path.Combine(AppContext.BaseDirectory, "Resources", "owl.png");
        bool hasIcon = File.Exists(owl);
        if (hasIcon)
        {
            File.Copy(owl, Path.Combine(folder, "Assets", "icon.png"), overwrite: true);
            WriteIco(owl, Path.Combine(folder, "icon.ico"));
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
        };
        settings.Save(Path.Combine(folder, ProjectSettings.FileName));

        Write(Path.Combine(folder, code + ".csproj"), Csproj(code, settings, hasIcon));
        Write(Path.Combine(folder, code + ".sln"), Solution(code));
        Write(Path.Combine(folder, "Program.cs"), ProgramCs());
        Write(Path.Combine(folder, ".gitignore"), "bin/\nobj/\nBuild/\n.vs/\n.owl/\n*.user\nbuild-errors.txt\n");
        ProjectFiles.EnsureBuildScripts(folder);

        foreach (var (file, text) in request.Template.Scripts(code))
            Write(Path.Combine(folder, "Scripts", file), text);

        if (settings.Template is "android-app" or "android-game")
            MobileTemplates.WriteProject(folder, settings);
        var scene = request.Template.Scene(code);
        Write(Path.Combine(folder, "Assets", "Scenes", "Main.scene"), SceneSerializer.ToJson(scene));

        EditorLog.Info($"Проект «{settings.Name}» создан: {folder}");
        return folder;
    }

    private static void Write(string path, string text) =>
        File.WriteAllText(path, text.Replace("\r\n", "\n").Replace("\n", "\r\n"), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));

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

          <!-- Движок NightOwl Engine. Путь редактор обновляет сам при открытии проекта. -->
          <Import Project="{SecurityElement.Escape(ProjectFiles.EnginePropsPath)}" />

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

    /// <summary>Значок .ico из PNG (Windows понимает PNG внутри .ico, если сторона ≤ 256).</summary>
    private static void WriteIco(string pngPath, string icoPath)
    {
        try
        {
            byte[] png = File.ReadAllBytes(pngPath);
            int width = (png[16] << 24) | (png[17] << 16) | (png[18] << 8) | png[19];
            int height = (png[20] << 24) | (png[21] << 16) | (png[22] << 8) | png[23];
            if (width > 256 || height > 256)
                return;
            using var stream = File.Create(icoPath);
            using var writer = new BinaryWriter(stream);
            writer.Write((ushort)0); // зарезервировано
            writer.Write((ushort)1); // тип: значок
            writer.Write((ushort)1); // одна картинка
            writer.Write((byte)(width == 256 ? 0 : width));
            writer.Write((byte)(height == 256 ? 0 : height));
            writer.Write((byte)0); // палитра
            writer.Write((byte)0);
            writer.Write((ushort)1); // плоскости
            writer.Write((ushort)32); // бит на пиксель
            writer.Write(png.Length);
            writer.Write(6 + 16); // данные сразу за заголовком
            writer.Write(png);
        }
        catch (Exception exception)
        {
            EditorLog.Warning("Не удалось сделать icon.ico: " + exception.Message);
        }
    }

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
