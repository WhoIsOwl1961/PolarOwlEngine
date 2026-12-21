using System.Text.Json;
using System.Text.Json.Serialization;

namespace Engine.Project;

/// <summary>
/// Настройки проекта игры: файл project.owl в папке проекта (рядом с .csproj).
/// Его создаёт и меняет редактор (Проект → Настройки), а при сборке он копируется рядом с .exe —
/// оттуда его читает ProjectGame.Launch().
/// </summary>
public sealed class ProjectSettings
{
    /// <summary>Имя файла настроек.</summary>
    public const string FileName = "project.owl";

    private static readonly JsonSerializerOptions s_options = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>Название игры: заголовок окна и имя в списке проектов.</summary>
    public string Name { get; set; } = "Game";

    /// <summary>Студия или автор: в свойствах .exe и в пути к сохранениям.</summary>
    public string Company { get; set; } = "";

    /// <summary>Версия игры (0.1.0).</summary>
    public string Version { get; set; } = "0.1.0";

    /// <summary>Сцена, с которой начинается игра (путь внутри Assets).</summary>
    public string StartScene { get; set; } = "Scenes/Main.scene";

    /// <summary>Ширина игры в виртуальных пикселях.</summary>
    public int Width { get; set; } = 1280;

    /// <summary>Высота игры в виртуальных пикселях.</summary>
    public int Height { get; set; } = 720;

    /// <summary>Пиксель-арт: масштабировать окно только в целое число раз.</summary>
    public bool PixelArt { get; set; }

    /// <summary>Можно ли тянуть окно игры мышью.</summary>
    public bool Resizable { get; set; } = true;

    /// <summary>Запускаться во весь экран.</summary>
    public bool Fullscreen { get; set; }

    /// <summary>Вертикальная синхронизация.</summary>
    public bool VSync { get; set; } = true;

    /// <summary>Ограничение FPS (0 — без ограничения).</summary>
    public int MaxFps { get; set; }

    /// <summary>Значок окна (PNG в Assets) или null.</summary>
    public string? Icon { get; set; }

    /// <summary>Показывать заставки при запуске (логотип BRUTAL обязателен для выпущенной игры).</summary>
    public bool ShowSplash { get; set; } = true;

    /// <summary>Название студии для заставки или null — без заставки студии.</summary>
    public string? StudioName { get; set; }

    /// <summary>Картинка студии для заставки (PNG в Assets) или null.</summary>
    public string? StudioLogo { get; set; }

    /// <summary>Каким шаблоном создан проект (для справки).</summary>
    public string? Template { get; set; }

    /// <summary>Прочитать настройки из файла. Файла нет или он испорчен — настройки по умолчанию.</summary>
    public static ProjectSettings Load(string path)
    {
        try
        {
            if (File.Exists(path))
                return JsonSerializer.Deserialize<ProjectSettings>(File.ReadAllText(path), s_options) ?? new ProjectSettings();
        }
        catch (Exception exception)
        {
            Console.WriteLine($"[Project] Не удалось прочитать {path}: {exception.Message}");
        }
        return new ProjectSettings();
    }

    /// <summary>Записать настройки в файл.</summary>
    public void Save(string path)
    {
        string? directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
            Directory.CreateDirectory(directory);
        File.WriteAllText(path, JsonSerializer.Serialize(this, s_options));
    }

    /// <summary>Настройки запуска игры. forEditor — запуск внутри редактора (без заставок).</summary>
    public GameConfig ToConfig(bool forEditor = false) => new()
    {
        Title = Name,
        Width = Math.Clamp(Width, 16, 8192),
        Height = Math.Clamp(Height, 16, 8192),
        IntegerScaling = PixelArt,
        Resizable = Resizable,
        Fullscreen = Fullscreen && !forEditor,
        VSync = VSync,
        MaxFps = MaxFps,
        Icon = string.IsNullOrWhiteSpace(Icon) ? null : Icon,
        ShowSplash = ShowSplash && !forEditor,
        StudioName = string.IsNullOrWhiteSpace(StudioName) ? null : StudioName,
        StudioLogo = string.IsNullOrWhiteSpace(StudioLogo) ? null : StudioLogo,
        SaveFolder = string.IsNullOrWhiteSpace(Company) ? Name : Company + "/" + Name,
        IsEditorPlay = forEditor,
    };
}
