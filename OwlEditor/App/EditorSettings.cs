using System.Text.Json;
using System.Text.Json.Serialization;

namespace OwlEditor;

internal enum EditorTheme { Dark, Light, System }

/* Недавний проект в лаунчере. */
internal sealed class RecentProject
{
    public string Path { get; set; } = "";

    public string Name { get; set; } = "";

    public DateTime LastOpened { get; set; }
}

/*
 * Настройки самого редактора (не проекта): недавние проекты, последняя папка, размер окна.
 * Файл %AppData%\OwlEngine\editor.json.
 */
internal sealed class EditorSettings
{
    private static readonly JsonSerializerOptions s_options = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static string Folder =>
        System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "OwlEngine");

    private static string FilePath => System.IO.Path.Combine(Folder, "editor.json");

    public List<RecentProject> Recent { get; set; } = new();

    /* Где в прошлый раз создавали проект. */
    public string? LastLocation { get; set; }

    /* Студия по умолчанию для новых проектов. */
    public string? LastCompany { get; set; }

    public string? DefaultProjectFolder { get; set; }
    public string? DefaultStudio { get; set; }
    public EditorTheme Theme { get; set; }

    private static string DocumentsFolder(string name) =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), name);

    public static string LegacyFolder => DocumentsFolder("NightOwl Engine");
    public static string DefaultFolder => DocumentsFolder("Polar Owl Engine");

    [JsonIgnore]
    public string ProjectFolderForNewProject =>
        DefaultProjectFolder ?? (string.Equals(LastLocation, LegacyFolder, StringComparison.OrdinalIgnoreCase)
            ? DefaultFolder : LastLocation ?? DefaultFolder);

    [JsonIgnore]
    public string ProjectFolderForOpen =>
        new[] { LastLocation, DefaultProjectFolder, DefaultFolder, LegacyFolder }
            .FirstOrDefault(Directory.Exists) ?? Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);

    public int WindowWidth { get; set; } = 1600;

    public int WindowHeight { get; set; } = 900;

    public bool Maximized { get; set; } = true;

    public static EditorSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<EditorSettings>(File.ReadAllText(FilePath), s_options) ?? new EditorSettings();
        }
        catch (Exception exception)
        {
            EditorLog.Warning($"Настройки редактора не прочитаны ({exception.Message}) — начинаю с чистых.");
        }
        return new EditorSettings();
    }

    public void Save() => TrySave();

    public bool TrySave()
    {
        try
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, s_options));
            return true;
        }
        catch (Exception exception)
        {
            EditorLog.Warning($"Не удалось сохранить настройки редактора: {exception.Message}");
            return false;
        }
    }

    /* Поднять проект наверх списка недавних. */
    public void Touch(string path, string name)
    {
        string full = System.IO.Path.GetFullPath(path);
        Recent.RemoveAll(r => string.Equals(System.IO.Path.GetFullPath(r.Path), full, StringComparison.OrdinalIgnoreCase));
        Recent.Insert(0, new RecentProject { Path = full, Name = name, LastOpened = DateTime.Now });
        if (Recent.Count > 20)
            Recent.RemoveRange(20, Recent.Count - 20);
        Save();
    }

    public void Forget(string path)
    {
        Recent.RemoveAll(r => string.Equals(r.Path, path, StringComparison.OrdinalIgnoreCase));
        Save();
    }
}
