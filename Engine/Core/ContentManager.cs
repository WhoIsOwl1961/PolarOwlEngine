using Engine.Audio;
using Engine.Graphics;
using Engine.Serialization;

namespace Engine;

/// <summary>
/// Менеджер ресурсов: загружает текстуры, шрифты и атласы из папки Assets и кэширует их.
/// Повторная загрузка того же файла ничего не стоит — вернётся уже загруженный объект.
/// Всё загруженное освобождается автоматически при закрытии игры.
/// </summary>
public sealed class ContentManager : IDisposable
{
    private readonly Dictionary<string, object> _items = new(StringComparer.OrdinalIgnoreCase);
    private Font? _defaultFont;
    private Font? _defaultFontLarge;
    private readonly Dictionary<int, Texture> _roundedRects = new();

    /// <summary>Папка с ресурсами рядом с .exe. По умолчанию Assets.</summary>
    public string RootDirectory { get; set; } = "Assets";

    /// <summary>Встроенный шрифт движка, 20 px (латиница и кириллица).</summary>
    public Font DefaultFont => _defaultFont ??= WithKey(Font.CreateDefault(large: false), BuiltinFont20);

    /// <summary>Встроенный шрифт движка, 40 px — для заголовков.</summary>
    public Font DefaultFontLarge => _defaultFontLarge ??= WithKey(Font.CreateDefault(large: true), BuiltinFont40);

    /// <summary>Сколько ресурсов сейчас загружено.</summary>
    public int Count => _items.Count;

    /// <summary>Полный путь к файлу ресурса: Content.GetPath("player.png") → ...\Assets\player.png.</summary>
    public string GetPath(string relativePath) =>
        Path.Combine(AppContext.BaseDirectory, RootDirectory, relativePath);

    /// <summary>Текстура из файла. pixelArt = true — чёткие пиксели без сглаживания.</summary>
    public Texture LoadTexture(string relativePath, bool pixelArt = false) =>
        GetOrCreate($"texture|{relativePath}|{pixelArt}", () => Texture.Load(GetPath(relativePath), pixelArt));

    /// <summary>Шрифт из .json, созданного Tools/bake_font.py.</summary>
    public Font LoadFont(string relativePath) =>
        GetOrCreate($"font|{relativePath}", () => Font.Load(GetPath(relativePath)));

    /// <summary>Атлас: текстура, нарезанная сеткой кадров одинакового размера.</summary>
    public SpriteSheet LoadSpriteSheet(string relativePath, int frameWidth, int frameHeight, bool pixelArt = true) =>
        GetOrCreate($"sheet|{relativePath}|{frameWidth}x{frameHeight}|{pixelArt}",
            () => SpriteSheet.FromGrid(LoadTexture(relativePath, pixelArt), frameWidth, frameHeight));

    /// <summary>Звук из WAV-файла (Assets/...): Content.LoadSound("Sounds/jump.wav").</summary>
    public SoundEffect LoadSound(string relativePath) =>
        GetOrCreate($"sound|{relativePath}", () => SoundEffect.Load(
            Audio ?? throw new InvalidOperationException("Звук доступен только внутри игры."), GetPath(relativePath)));

    internal AudioSystem? Audio { get; set; }

    /// <summary>
    /// Любой ресурс по ключу: создаётся один раз, дальше берётся из кэша.
    /// Например, сгенерированная текстура: Content.GetOrCreate("circle", () => Texture.CreateCircle(32, Color.White)).
    /// </summary>
    public T GetOrCreate<T>(string key, Func<T> create) where T : class
    {
        if (_items.TryGetValue(key, out var existing))
        {
            return existing as T ?? throw new InvalidOperationException(
                $"Ресурс «{key}» уже загружен как {existing.GetType().Name}, а не {typeof(T).Name}.");
        }
        // Замер только для промаха кэша; повторный доступ не смешивается с холодной загрузкой.
        using var profile = CpuProfiler.Scope(typeof(T) == typeof(Texture) ? "Asset.CacheMiss.Texture" :
            typeof(T) == typeof(SoundEffect) ? "Asset.CacheMiss.Sound" :
            typeof(T) == typeof(Font) ? "Asset.CacheMiss.Font" :
            typeof(T) == typeof(SpriteSheet) ? "Asset.CacheMiss.SpriteSheet" :
            typeof(T) == typeof(Prefab) ? "Asset.CacheMiss.Prefab" : "Asset.CacheMiss.Other");
        var item = create();
        _items[key] = item;
        // Ресурс запоминает свой ключ: так сцена в JSON может на него сослаться.
        switch (item)
        {
            case Texture texture:
                texture.AssetKey ??= key;
                break;
            case Font font:
                font.AssetKey ??= key;
                break;
            case SpriteSheet sheet:
                sheet.AssetKey ??= key;
                break;
            case SoundEffect sound:
                sound.AssetKey ??= key;
                break;
            case Prefab prefab:
                prefab.AssetKey ??= key;
                break;
        }
        return item;
    }

    private const string BuiltinFont20 = "builtin|font20";
    private const string BuiltinFont40 = "builtin|font40";
    private const string BuiltinWhite = "builtin|white";
    private const string BuiltinCircle = "builtin|circle";

    /// <summary>Белый квадрат 32×32 — заготовка для прямоугольников (тонируй через Color, размер — Scale).</summary>
    public Texture WhiteTexture => GetOrCreate(BuiltinWhite, () => Texture.CreateSolid(Color.White, 32, 32));

    /// <summary>Белый круг 64×64 — заготовка для мячей и частиц.</summary>
    public Texture CircleTexture => GetOrCreate(BuiltinCircle, () => Texture.CreateCircle(64, Color.White));

    private static Font WithKey(Font font, string key)
    {
        font.AssetKey = key;
        return font;
    }

    /// <summary>Префаб — заготовка объекта в JSON (Assets/...): Content.LoadPrefab("Prefabs/box.prefab").</summary>
    public Prefab LoadPrefab(string relativePath) =>
        GetOrCreate($"prefab|{relativePath}", () => Prefab.Load(GetPath(relativePath)));

    /// <summary>Полный путь к папке Assets рядом с игрой.</summary>
    public string AssetsDirectory => Path.Combine(AppContext.BaseDirectory, RootDirectory);

    /// <summary>
    /// Папка Assets самого проекта (исходники), если игра запущена из Visual Studio: bin\Debug\... → вверх до .csproj.
    /// Редактор сохраняет сцены и туда, иначе они пропали бы при следующей сборке. null — проект не найден.
    /// </summary>
    public string? FindProjectAssetsDirectory()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        for (int depth = 0; directory is not null && depth < 8; depth++, directory = directory.Parent)
        {
            if (directory.EnumerateFiles("*.csproj").Any())
            {
                string assets = Path.Combine(directory.FullName, RootDirectory);
                return Directory.Exists(assets) ? assets : null;
            }
        }
        return null;
    }

    /// <summary>Все загруженные ресурсы нужного типа (для списков в редакторе).</summary>
    public IEnumerable<T> GetLoaded<T>() where T : class
    {
        if (typeof(T) == typeof(Font))
        {
            yield return (T)(object)DefaultFont;
            yield return (T)(object)DefaultFontLarge;
        }
        foreach (var item in _items.Values)
        {
            if (item is T typed)
                yield return typed;
        }
    }

    /// <summary>
    /// Ресурс по ключу (AssetKey) — так загрузчик сцен находит текстуры, шрифты, атласы и звуки.
    /// Ресурсы, созданные кодом (GetOrCreate со своим ключом), находятся, только если уже созданы.
    /// </summary>
    public object? ResolveAsset(string key)
    {
        using var profile = CpuProfiler.Scope("Asset.Resolve");
        if (string.IsNullOrEmpty(key))
            return null;
        if (_items.TryGetValue(key, out var existing))
            return existing;
        if (key == BuiltinFont20)
            return DefaultFont;
        if (key == BuiltinFont40)
            return DefaultFontLarge;
        if (key == BuiltinWhite)
            return WhiteTexture;
        if (key == BuiltinCircle)
            return CircleTexture;

        string[] parts = key.Split('|');
        try
        {
            switch (parts[0])
            {
                case "texture" when parts.Length >= 3:
                    return LoadTexture(parts[1], bool.Parse(parts[2]));
                case "font" when parts.Length >= 2:
                    return LoadFont(parts[1]);
                case "sheet" when parts.Length >= 4:
                    var size = parts[2].Split('x');
                    return LoadSpriteSheet(parts[1], int.Parse(size[0]), int.Parse(size[1]), bool.Parse(parts[3]));
                case "sound" when parts.Length >= 2:
                    return LoadSound(parts[1]);
                case "prefab" when parts.Length >= 2:
                    return LoadPrefab(parts[1]);
            }
        }
        catch (Exception exception) when (exception is IOException or FormatException or InvalidDataException or NotSupportedException)
        {
            Console.WriteLine($"[Content] Не удалось загрузить «{key}»: {exception.Message}");
            return null;
        }

        Console.WriteLine($"[Content] Ресурс «{key}» создаётся кодом — создай его до загрузки сцены (например, в Load игры).");
        return null;
    }

    /// <summary>Белый скруглённый прямоугольник для интерфейса (кэш по радиусу).</summary>
    internal Texture GetRoundedRect(int radius)
    {
        if (!_roundedRects.TryGetValue(radius, out var texture))
        {
            texture = Texture.CreateRoundedRect(radius);
            _roundedRects[radius] = texture;
        }
        return texture;
    }

    /// <summary>Освободить все загруженные ресурсы.</summary>
    public void Unload()
    {
        var resources = _items.Values.OfType<IDisposable>()
            .Concat(_roundedRects.Values)
            .Concat(new IDisposable?[] { _defaultFont, _defaultFontLarge }.OfType<IDisposable>())
            .Distinct<IDisposable>(ReferenceEqualityComparer.Instance).ToArray();
        _items.Clear();
        _roundedRects.Clear();
        _defaultFont = null;
        _defaultFontLarge = null;
        foreach (var resource in resources)
        {
            try { resource.Dispose(); }
            catch (Exception exception) { Console.Error.WriteLine($"[Content] Не удалось освободить ресурс: {exception.Message}"); }
        }
    }

    public void Dispose() => Unload();
}
