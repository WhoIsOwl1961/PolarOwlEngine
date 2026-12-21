using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Engine.Audio;

namespace UnityEngine;

/// <summary>
/// Загрузка из папки Assets/Resources, как в Unity: путь без расширения, через «/».
/// Resources.Load&lt;Texture2D&gt;("UI/panel"), Load&lt;Sprite&gt;(...) (вся картинка, pivot в центре, 100 пикселей на единицу),
/// Load&lt;AudioClip&gt;("Sounds/click") (WAV), Load&lt;TextAsset&gt;("Data/levels") (.txt, .json, .xml, .csv, .bytes).
/// Повторная загрузка того же пути возвращает тот же объект.
/// </summary>
public static class Resources
{
    private static readonly string[] s_imageExtensions = [".png", ".jpg", ".jpeg", ".bmp", ".tga"];
    private static readonly string[] s_audioExtensions = [".wav"];
    private static readonly string[] s_textExtensions = [".txt", ".json", ".xml", ".csv", ".bytes", ".html", ".htm", ".yaml", ".md"];
    private static readonly Dictionary<string, object> s_cache = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Папка Resources игры.</summary>
    public static string RootPath => Path.Combine(UnityRuntime.ContentRoot, "Resources");

    public static T Load<T>(string path) where T : Object => Load(path, typeof(T)) as T;

    public static Object Load(string path) => Load(path, typeof(Object));

    public static Object Load(string path, Type systemTypeInstance)
    {
        if (string.IsNullOrEmpty(path))
            return null;
        path = path.Replace('\\', '/').Trim('/');
        string key = systemTypeInstance.FullName + "|" + path;
        if (s_cache.TryGetValue(key, out var cached) && cached is Object alive && alive)
            return alive;

        Object result = null;
        try
        {
            if (systemTypeInstance == typeof(Texture2D) || systemTypeInstance == typeof(Texture))
                result = LoadTexture(path);
            else if (systemTypeInstance == typeof(Sprite))
                result = LoadSprite(path);
            else if (systemTypeInstance == typeof(AudioClip))
                result = LoadAudio(path);
            else if (systemTypeInstance == typeof(TextAsset))
                result = LoadText(path);
            else if (systemTypeInstance == typeof(Font))
                result = LoadFont(path);
            else if (systemTypeInstance == typeof(Object))
                result = LoadAny(path);
            else if (systemTypeInstance == typeof(GameObject))
                Debug.LogWarning($"Resources.Load<GameObject>(\"{path}\"): префабы Unity не поддерживаются — собери объект кодом или используй префабы движка (Content.LoadPrefab).");
            else
                Debug.LogWarning($"Resources.Load: тип {systemTypeInstance.Name} не поддерживается.");
        }
        catch (Exception exception)
        {
            Debug.LogError($"Resources.Load(\"{path}\"): {exception.Message}");
            return null;
        }

        if (result is not null)
            s_cache[key] = result;
        return result;
    }

    /// <summary>Все ресурсы нужного типа в папке Resources/path.</summary>
    public static T[] LoadAll<T>(string path) where T : Object
    {
        string folder = Path.Combine(RootPath, path.Replace('/', Path.DirectorySeparatorChar));
        if (!Directory.Exists(folder))
            return Array.Empty<T>();
        var results = new List<T>();
        foreach (string file in Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
        {
            string relative = Path.GetRelativePath(RootPath, file).Replace('\\', '/');
            string withoutExtension = relative[..^Path.GetExtension(relative).Length];
            if (Load(withoutExtension, typeof(T)) is T asset && !results.Contains(asset))
                results.Add(asset);
        }
        return results.ToArray();
    }

    /// <summary>Встроенный ресурс: для Font (Arial.ttf, LegacyRuntime.ttf) — шрифт движка по умолчанию.</summary>
    public static T GetBuiltinResource<T>(string path) where T : Object =>
        typeof(T) == typeof(Font) ? (T)(Object)new Font(Path.GetFileNameWithoutExtension(path ?? "Default")) : null;

    public static Object GetBuiltinResource(Type type, string path) =>
        type == typeof(Font) ? new Font(Path.GetFileNameWithoutExtension(path ?? "Default")) : null;

    public static void UnloadAsset(Object assetToUnload)
    {
    }

    public static AsyncOperation UnloadUnusedAssets() => new();

    /// <summary>Забыть загруженное (новая игра).</summary>
    internal static void ClearCache()
    {
        var assets = s_cache.Values.OfType<Object>().Distinct().ToArray();
        s_cache.Clear();
        foreach (var asset in assets)
        {
            try { asset.DestroyAsset(); }
            catch (Exception exception) { Debug.LogException(exception); }
        }
    }

    private static string Find(string path, string[] extensions)
    {
        string basePath = Path.Combine(RootPath, path.Replace('/', Path.DirectorySeparatorChar));
        foreach (string extension in extensions)
        {
            string candidate = basePath + extension;
            if (File.Exists(candidate))
                return candidate;
        }
        return File.Exists(basePath) ? basePath : null;
    }

    private static string Relative(string fullPath) => Path.GetRelativePath(UnityRuntime.ContentRoot, fullPath);

    private static Texture2D LoadTexture(string path)
    {
        string file = Find(path, s_imageExtensions);
        if (file is null)
            return null;
        var game = UnityRuntime.Game;
        // Через Content движка: текстура освободится вместе с остальными ресурсами игры.
        var native = game is not null
            ? game.Content.LoadTexture(Relative(file), pixelArt: false)
            : Engine.Graphics.Texture.Load(file);
        return new Texture2D(native, Path.GetFileNameWithoutExtension(file));
    }

    private static Sprite LoadSprite(string path)
    {
        var texture = Load<Texture2D>(path);
        if (texture is null)
            return null;
        var sprite = Sprite.Create(texture, new Rect(0f, 0f, texture.width, texture.height), new Vector2(0.5f, 0.5f), 100f);
        if (sprite is not null)
            sprite.name = texture.name;
        return sprite;
    }

    private static AudioClip LoadAudio(string path)
    {
        string file = Find(path, s_audioExtensions);
        var game = UnityRuntime.Game;
        if (file is null || game is null)
            return null;
        SoundEffect sound = game.Content.LoadSound(Relative(file));
        return new AudioClip(sound, Path.GetFileNameWithoutExtension(file));
    }

    private static TextAsset LoadText(string path)
    {
        string file = Find(path, s_textExtensions);
        return file is null ? null : new TextAsset(Path.GetFileNameWithoutExtension(file), File.ReadAllBytes(file));
    }

    /// <summary>Шрифт из .json (Tools/bake_font.py) рядом с картинкой атласа.</summary>
    private static Font LoadFont(string path)
    {
        string file = Find(path, [".json"]);
        var game = UnityRuntime.Game;
        if (file is null || game is null)
            return null;
        return new Font(game.Content.LoadFont(Relative(file)), Path.GetFileNameWithoutExtension(file));
    }

    private static Object LoadAny(string path)
    {
        if (Find(path, s_imageExtensions) is not null)
            return Load<Texture2D>(path);
        if (Find(path, s_audioExtensions) is not null)
            return Load<AudioClip>(path);
        if (Find(path, s_textExtensions) is not null)
            return Load<TextAsset>(path);
        return null;
    }
}

/// <summary>Асинхронная операция (здесь всё загружается сразу: isDone = true).</summary>
public class AsyncOperation : YieldInstruction
{
    public bool isDone => true;

    public float progress => 1f;

    public bool allowSceneActivation { get; set; } = true;

    public int priority { get; set; }
}
