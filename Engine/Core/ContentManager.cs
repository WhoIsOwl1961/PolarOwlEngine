using Engine.Audio;
using Engine.Graphics;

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
    public Font DefaultFont => _defaultFont ??= Font.CreateDefault(large: false);

    /// <summary>Встроенный шрифт движка, 40 px — для заголовков.</summary>
    public Font DefaultFontLarge => _defaultFontLarge ??= Font.CreateDefault(large: true);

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
        var item = create();
        _items[key] = item;
        return item;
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
        foreach (var item in _items.Values)
            (item as IDisposable)?.Dispose();
        _items.Clear();
        foreach (var texture in _roundedRects.Values)
            texture.Dispose();
        _roundedRects.Clear();
        _defaultFont?.Dispose();
        _defaultFontLarge?.Dispose();
        _defaultFont = null;
        _defaultFontLarge = null;
    }

    public void Dispose() => Unload();
}
