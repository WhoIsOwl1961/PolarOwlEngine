using System.Numerics;
using System.Text.Json;

namespace OwlEditor;

/// <summary>
/// Что редактор помнит о проекте между запусками: открытая сцена, где стояла камера окна «Сцена»,
/// включены ли сетка и коллайдеры. Файл .owl/editor.json в папке проекта (в git не нужен).
/// </summary>
internal sealed class ProjectState
{
    private static readonly JsonSerializerOptions s_options = new() { WriteIndented = true };

    public string? LastScene { get; set; }

    public float CameraX { get; set; }

    public float CameraY { get; set; }

    public float CameraZoom { get; set; } = 1f;

    public bool ShowGrid { get; set; } = true;

    public bool ShowColliders { get; set; } = true;

    public string? BrowserFolder { get; set; }

    [System.Text.Json.Serialization.JsonIgnore]
    public Vector2 CameraPosition
    {
        get => new(CameraX, CameraY);
        set
        {
            CameraX = value.X;
            CameraY = value.Y;
        }
    }

    private static string PathFor(string projectDir) => Path.Combine(projectDir, ".owl", "editor.json");

    public static ProjectState Load(string projectDir)
    {
        try
        {
            string path = PathFor(projectDir);
            if (File.Exists(path))
                return JsonSerializer.Deserialize<ProjectState>(File.ReadAllText(path), s_options) ?? new ProjectState();
        }
        catch (Exception)
        {
            // не страшно — начнём с чистого состояния
        }
        return new ProjectState();
    }

    public void Save(string projectDir)
    {
        try
        {
            string path = PathFor(projectDir);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, JsonSerializer.Serialize(this, s_options));
            // Папка служебная — скрыть её в Проводнике.
            var info = new DirectoryInfo(Path.GetDirectoryName(path)!);
            if (!info.Attributes.HasFlag(FileAttributes.Hidden))
                info.Attributes |= FileAttributes.Hidden;
        }
        catch (Exception)
        {
        }
    }
}
