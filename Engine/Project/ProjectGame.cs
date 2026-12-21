using System.Reflection;
using Engine.Serialization;

namespace Engine.Project;

/// <summary>
/// Игра из проекта редактора: окно и разрешение берутся из project.owl,
/// первая сцена — StartScene (файл .scene в Assets). Своя логика — в компонентах (папка Scripts).
/// Точка входа проекта (Program.cs): ProjectGame.Launch();
/// </summary>
public class ProjectGame : Game
{
    public ProjectGame(ProjectSettings settings)
        : this(settings, forEditor: false)
    {
    }

    internal ProjectGame(ProjectSettings settings, bool forEditor)
        : base(settings.ToConfig(forEditor))
    {
        Settings = settings;
    }

    /// <summary>Настройки проекта (project.owl).</summary>
    public ProjectSettings Settings { get; }

    /// <summary>Прочитать project.owl рядом с .exe и запустить игру. Возвращается, когда окно закрыто.</summary>
    public static void Launch()
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        string path = Path.Combine(AppContext.BaseDirectory, ProjectSettings.FileName);
        if (!File.Exists(path))
            Console.WriteLine($"[Project] Нет файла {ProjectSettings.FileName} рядом с игрой — настройки по умолчанию.");
        new ProjectGame(ProjectSettings.Load(path)).Run();
    }

    protected internal override void Load()
    {
        AttachUnityCompat(this, Assembly.GetEntryAssembly());
        if (string.IsNullOrWhiteSpace(Settings.StartScene))
        {
            Console.WriteLine("[Project] Стартовая сцена не задана (Проект → Настройки в редакторе).");
            LoadScene(new FileScene((string?)null));
            return;
        }
        LoadScene(new FileScene(Settings.StartScene));
    }

    /// <summary>
    /// Если код игры написан на слое Unity (ссылается на Engine.UnityCompat), подключить его:
    /// [RuntimeInitializeOnLoadMethod], Application.quitting, Time, мышь для OnMouseDown.
    /// Движок о слое ничего не знает — вызов через отражение.
    /// </summary>
    internal static void AttachUnityCompat(Game game, Assembly? scripts)
    {
        const string compat = "Engine.UnityCompat";
        if (scripts is null || !scripts.GetReferencedAssemblies().Any(n => n.Name == compat))
            return;
        try
        {
            var assembly = Assembly.Load(new AssemblyName(compat));
            var attach = assembly.GetType("UnityEngine.UnityRuntime")?.GetMethod("Attach", BindingFlags.Public | BindingFlags.Static);
            attach?.Invoke(null, [game, new[] { scripts }]);
        }
        catch (Exception exception)
        {
            Console.WriteLine($"[Unity] Не удалось подключить слой совместимости: {exception.GetBaseException().Message}");
        }
    }
}
