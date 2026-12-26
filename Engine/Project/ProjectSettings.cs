using System.Text.Json;
using System.Text.Json.Serialization;

namespace Engine.Project;

/*
 * Настройки проекта игры: файл project.owl в папке проекта (рядом с .csproj).
 * Его создаёт и меняет редактор (Проект → Настройки), а при сборке он копируется рядом с .exe —
 * оттуда его читает ProjectGame.Launch().
 */
public sealed class ProjectSettings
{
    /* Имя файла настроек. */
    public const string FileName = "project.owl";

    private static readonly JsonSerializerOptions s_options = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /* Название игры: заголовок окна и имя в списке проектов. */
    public string Name { get; set; } = "Game";

    /* Студия или автор: в свойствах .exe и в пути к сохранениям. */
    public string Company { get; set; } = "";

    /* Версия игры (0.1.0). */
    public string Version { get; set; } = "0.1.0";

    /* Сцена, с которой начинается игра (путь внутри Assets). */
    public string StartScene { get; set; } = "Scenes/Main.scene";

    /* Ширина игры в виртуальных пикселях. */
    public int Width { get; set; } = 1280;

    /* Высота игры в виртуальных пикселях. */
    public int Height { get; set; } = 720;

    /* Пиксель-арт: масштабировать окно только в целое число раз. */
    public bool PixelArt { get; set; }

    /* Можно ли тянуть окно игры мышью. */
    public bool Resizable { get; set; } = true;

    /* Запускаться во весь экран. */
    public bool Fullscreen { get; set; }

    /* Вертикальная синхронизация. */
    public bool VSync { get; set; } = true;

    /* Ограничение FPS (0 — без ограничения). */
    public int MaxFps { get; set; }

    /* Значок окна (PNG в Assets) или null. */
    public string? Icon { get; set; }

    /* Показывать заставки при запуске (логотип BRUTAL обязателен для выпущенной игры). */
    public bool ShowSplash { get; set; } = true;

    /* Название студии для заставки или null — без заставки студии. */
    public string? StudioName { get; set; }

    /* Картинка студии для заставки (PNG в Assets) или null. */
    public string? StudioLogo { get; set; }

    /* Каким шаблоном создан проект (для справки). */
    public string? Template { get; set; }

    public string ScriptLanguage { get; set; } = "C#";

    /* Прочитать настройки из файла. Файла нет или он испорчен — настройки по умолчанию. */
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

    /* Записать настройки в файл. */
    public void Save(string path)
    {
        string? directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
            Directory.CreateDirectory(directory);
        File.WriteAllText(path, JsonSerializer.Serialize(this, s_options));
    }

    /* Настройки запуска игры. forEditor — запуск внутри редактора (без заставок). */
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
