using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Engine;

/// <summary>
/// Сохранения: любой свой класс → JSON-файл в папке игры (%AppData%\ИмяИгры).
///   Saves.Save("slot1", progress);                       // записать
///   if (Saves.TryLoad("slot1", out Progress? p)) ...     // прочитать
///   var p = Saves.LoadOrNew&lt;Progress&gt;("slot1");          // прочитать или создать новый
/// Сохраняются публичные свойства и поля. Запись надёжная: сначала во временный файл,
/// прошлое сохранение остаётся копией .bak — если файл повредится, загрузится копия.
/// </summary>
public sealed class SaveSystem
{
    internal static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        IncludeFields = true,
        PropertyNameCaseInsensitive = true,
        Converters = { new Vector2JsonConverter() },
    };

    internal SaveSystem(string folderName)
    {
        // Можно с подпапкой: "Студия/Игра".
        var parts = folderName.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(SanitizeName)
            .Prepend(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData))
            .ToArray();
        FolderPath = Path.Combine(parts);
    }

    /// <summary>Папка с сохранениями.</summary>
    public string FolderPath { get; }

    /// <summary>Путь к файлу слота.</summary>
    public string GetPath(string slot) => Path.Combine(FolderPath, SanitizeName(slot) + ".json");

    /// <summary>Сохранить данные в слот (файл перезаписывается).</summary>
    public void Save<T>(string slot, T data)
    {
        Directory.CreateDirectory(FolderPath);
        string path = GetPath(slot);
        WriteAtomic(path, JsonSerializer.Serialize(data, JsonOptions));
    }

    /// <summary>Прочитать слот. false — слота нет или файл повреждён (и копии тоже нет).</summary>
    public bool TryLoad<T>(string slot, [MaybeNullWhen(false)] out T data)
    {
        string path = GetPath(slot);
        if (TryRead(path, out data))
            return true;
        if (TryRead(path + ".bak", out data))
        {
            Console.WriteLine($"[Saves] Слот «{slot}» повреждён — загружена резервная копия.");
            return true;
        }
        data = default;
        return false;
    }

    /// <summary>Прочитать слот или получить default (null для классов).</summary>
    public T? Load<T>(string slot) => TryLoad(slot, out T? data) ? data : default;

    /// <summary>Прочитать слот или создать новый объект (первый запуск).</summary>
    public T LoadOrNew<T>(string slot) where T : new() => TryLoad(slot, out T? data) ? data : new T();

    public bool Exists(string slot) => File.Exists(GetPath(slot));

    /// <summary>Удалить слот вместе с резервной копией.</summary>
    public void Delete(string slot)
    {
        string path = GetPath(slot);
        File.Delete(path);
        File.Delete(path + ".bak");
    }

    /// <summary>Имена всех сохранённых слотов.</summary>
    public IReadOnlyList<string> GetSlots()
    {
        if (!Directory.Exists(FolderPath))
            return Array.Empty<string>();
        return Directory.GetFiles(FolderPath, "*.json")
            .Select(file => Path.GetFileNameWithoutExtension(file))
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    internal static void WriteAtomic(string path, string text)
    {
        string temp = path + ".tmp";
        File.WriteAllText(temp, text);
        if (File.Exists(path))
            File.Copy(path, path + ".bak", overwrite: true);
        File.Move(temp, path, overwrite: true);
    }

    private static bool TryRead<T>(string path, [MaybeNullWhen(false)] out T data)
    {
        data = default;
        if (!File.Exists(path))
            return false;
        try
        {
            data = JsonSerializer.Deserialize<T>(File.ReadAllText(path), JsonOptions);
            return data is not null;
        }
        catch (Exception exception) when (exception is JsonException or IOException or NotSupportedException)
        {
            Console.WriteLine($"[Saves] Не удалось прочитать {Path.GetFileName(path)}: {exception.Message}");
            return false;
        }
    }

    internal static string SanitizeName(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return "Game";
        var invalid = Path.GetInvalidFileNameChars();
        var chars = name.Trim().Select(c => invalid.Contains(c) ? '_' : c).ToArray();
        return new string(chars);
    }
}

/// <summary>
/// Настройки игрока «ключ → значение» (громкость, полный экран, имя) в файле preferences.cfg.
/// Записываются на диск при выходе из игры или вызовом Save().
///   Prefs.SetFloat("music", 0.7f);   float music = Prefs.GetFloat("music", 1f);
/// </summary>
public sealed class Preferences
{
    private readonly string _path;
    private Dictionary<string, string>? _values;
    private bool _dirty;

    internal Preferences(string folderPath) => _path = Path.Combine(folderPath, "preferences.cfg");

    /// <summary>Есть несохранённые изменения.</summary>
    public bool HasChanges => _dirty;

    private Dictionary<string, string> Values => _values ??= ReadFile();

    public bool HasKey(string key) => Values.ContainsKey(key);

    public void DeleteKey(string key) => _dirty |= Values.Remove(key);

    public string GetString(string key, string defaultValue = "") =>
        Values.TryGetValue(key, out var value) ? value : defaultValue;

    public int GetInt(string key, int defaultValue = 0) =>
        Values.TryGetValue(key, out var value) && int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int result)
            ? result
            : defaultValue;

    public float GetFloat(string key, float defaultValue = 0f) =>
        Values.TryGetValue(key, out var value) && float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out float result)
            ? result
            : defaultValue;

    public bool GetBool(string key, bool defaultValue = false) =>
        Values.TryGetValue(key, out var value) && bool.TryParse(value, out bool result) ? result : defaultValue;

    public void SetString(string key, string value) => Set(key, value ?? "");

    public void SetInt(string key, int value) => Set(key, value.ToString(CultureInfo.InvariantCulture));

    public void SetFloat(string key, float value) => Set(key, value.ToString("R", CultureInfo.InvariantCulture));

    public void SetBool(string key, bool value) => Set(key, value ? "true" : "false");

    /// <summary>Записать на диск сейчас (иначе — автоматически при выходе).</summary>
    public void Save()
    {
        if (_values is null)
            return;
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        SaveSystem.WriteAtomic(_path, JsonSerializer.Serialize(_values, SaveSystem.JsonOptions));
        _dirty = false;
    }

    internal void SaveIfChanged()
    {
        if (!_dirty)
            return;
        try
        {
            Save();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Console.WriteLine($"[Prefs] Не удалось сохранить настройки: {exception.Message}");
        }
    }

    private void Set(string key, string value)
    {
        if (Values.TryGetValue(key, out var old) && old == value)
            return;
        Values[key] = value;
        _dirty = true;
    }

    private Dictionary<string, string> ReadFile()
    {
        foreach (string path in new[] { _path, _path + ".bak" })
        {
            if (!File.Exists(path))
                continue;
            try
            {
                var values = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path), SaveSystem.JsonOptions);
                if (values is not null)
                    return new Dictionary<string, string>(values, StringComparer.Ordinal);
            }
            catch (Exception exception) when (exception is JsonException or IOException)
            {
                Console.WriteLine($"[Prefs] Файл настроек повреждён ({exception.Message}).");
            }
        }
        return new Dictionary<string, string>(StringComparer.Ordinal);
    }
}

/// <summary>Vector2 в JSON — как [x, y].</summary>
internal sealed class Vector2JsonConverter : JsonConverter<Vector2>
{
    public override Vector2 Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.StartArray)
        {
            reader.Read();
            float x = reader.GetSingle();
            reader.Read();
            float y = reader.GetSingle();
            reader.Read(); // ]
            return new Vector2(x, y);
        }
        if (reader.TokenType == JsonTokenType.StartObject)
        {
            float x = 0f, y = 0f;
            while (reader.Read() && reader.TokenType != JsonTokenType.EndObject)
            {
                string? name = reader.GetString();
                reader.Read();
                if (string.Equals(name, "X", StringComparison.OrdinalIgnoreCase))
                    x = reader.GetSingle();
                else if (string.Equals(name, "Y", StringComparison.OrdinalIgnoreCase))
                    y = reader.GetSingle();
                else
                    reader.Skip();
            }
            return new Vector2(x, y);
        }
        throw new JsonException("Ожидался Vector2 в виде [x, y].");
    }

    public override void Write(Utf8JsonWriter writer, Vector2 value, JsonSerializerOptions options)
    {
        writer.WriteStartArray();
        writer.WriteNumberValue(value.X);
        writer.WriteNumberValue(value.Y);
        writer.WriteEndArray();
    }
}
