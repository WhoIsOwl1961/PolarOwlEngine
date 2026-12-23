using System.Numerics;
using System.Text.Json;

namespace Engine.Graphics;

/* Выравнивание строк внутри блока текста. */
public enum TextAlign
{
    Left,
    Center,
    Right,
}

/*
 * Шрифт: атлас с буквами (текстура) и описание, где какая буква и как её ставить.
 * Встроенный шрифт (DejaVu Sans, латиница + кириллица): Content.DefaultFont и Content.DefaultFontLarge.
 * Свой шрифт: запеки его скриптом Tools/bake_font.py и загрузи через Content.LoadFont("Fonts/имя.json").
 */
public sealed class Font : IDisposable
{
    private const int FastTableSize = 0x500; // латиница, знаки, кириллица — без поиска в словаре

    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    private readonly Glyph[] _fast = new Glyph[FastTableSize];
    private readonly bool[] _hasFast = new bool[FastTableSize];
    private readonly Dictionary<int, Glyph> _other = new();
    private readonly Glyph _fallback;
    private readonly bool _ownsTexture;

    private Font(Texture texture, FontFile data, bool ownsTexture)
    {
        Texture = texture;
        _ownsTexture = ownsTexture;
        Size = data.Size;
        LineHeight = data.LineHeight;
        Baseline = data.Base;

        foreach (var entry in data.Glyphs)
        {
            var glyph = new Glyph(new RectInt(entry.X, entry.Y, entry.W, entry.H), entry.Ox, entry.Oy, entry.Adv);
            if (entry.C >= 0 && entry.C < FastTableSize)
            {
                _fast[entry.C] = glyph;
                _hasFast[entry.C] = true;
            }
            else
            {
                _other[entry.C] = glyph;
            }
        }

        _fallback = TryGetGlyph('?', out var question) ? question : new Glyph(default, 0, 0, Size / 2);
    }

    /* Положение и размеры одной буквы. Offset — от левого верхнего угла строки. */
    public readonly record struct Glyph(RectInt Source, int OffsetX, int OffsetY, int Advance);

    /*
     * Откуда ресурс: ключ в Content (например, "texture|player.png|True").
     * По нему сцены и префабы в JSON ссылаются на ресурс. null — создан кодом не через Content.
     */
    public string? AssetKey { get; internal set; }

    public Texture Texture { get; }

    /* Размер, в котором шрифт запечён (пиксели). */
    public int Size { get; }

    /* Расстояние между строками (пиксели при масштабе 1). */
    public int LineHeight { get; }

    /* Расстояние от верха строки до базовой линии букв. */
    public int Baseline { get; }

    /* Загрузить шрифт из .json, созданного Tools/bake_font.py (картинка лежит рядом). */
    public static Font Load(string jsonPath)
    {
        if (!File.Exists(jsonPath))
            throw new FileNotFoundException($"Шрифт не найден: {jsonPath}", jsonPath);

        var data = Parse(File.ReadAllText(jsonPath), jsonPath);
        string directory = Path.GetDirectoryName(jsonPath) ?? "";
        var texture = Texture.Load(Path.Combine(directory, data.Texture ?? ""), pixelArt: false);
        return new Font(texture, data, ownsTexture: true);
    }

    /* Встроенный шрифт движка: 20 px или 40 px (large). */
    internal static Font CreateDefault(bool large)
    {
        string name = large ? "DefaultFont40" : "DefaultFont20";
        var assembly = typeof(Font).Assembly;

        using var jsonStream = assembly.GetManifestResourceStream($"Engine.Resources.{name}.json")
            ?? throw new InvalidOperationException($"Нет встроенного ресурса {name}.json");
        using var reader = new StreamReader(jsonStream);
        var data = Parse(reader.ReadToEnd(), name);

        using var pngStream = assembly.GetManifestResourceStream($"Engine.Resources.{name}.png")
            ?? throw new InvalidOperationException($"Нет встроенного ресурса {name}.png");
        using var memory = new MemoryStream();
        pngStream.CopyTo(memory);
        var texture = Texture.LoadFromMemory(memory.GetBuffer().AsSpan(0, (int)memory.Length), pixelArt: false);

        return new Font(texture, data, ownsTexture: true);
    }

    public bool TryGetGlyph(int codepoint, out Glyph glyph)
    {
        if (codepoint >= 0 && codepoint < FastTableSize)
        {
            glyph = _fast[codepoint];
            return _hasFast[codepoint];
        }
        return _other.TryGetValue(codepoint, out glyph);
    }

    /* Буква или «?», если такой в шрифте нет. */
    public Glyph GetGlyph(int codepoint) => TryGetGlyph(codepoint, out var glyph) ? glyph : _fallback;

    /* Размер блока текста в пикселях (с учётом переносов строк \n). */
    public Vector2 MeasureString(string text, float scale = 1f)
    {
        float maxWidth = 0f;
        float lineWidth = 0f;
        int lines = 1;
        foreach (char c in text)
        {
            if (c == '\n')
            {
                maxWidth = MathF.Max(maxWidth, lineWidth);
                lineWidth = 0f;
                lines++;
                continue;
            }
            if (c == '\r')
                continue;
            lineWidth += GetGlyph(c).Advance;
        }
        maxWidth = MathF.Max(maxWidth, lineWidth);
        return new Vector2(maxWidth, lines * LineHeight) * scale;
    }

    /* Ширина одной строки, начиная с позиции start (до \n или конца текста). */
    public float MeasureLine(string text, int start, float scale = 1f)
    {
        float width = 0f;
        for (int i = start; i < text.Length && text[i] != '\n'; i++)
        {
            if (text[i] != '\r')
                width += GetGlyph(text[i]).Advance;
        }
        return width * scale;
    }

    public void Dispose()
    {
        if (_ownsTexture)
            Texture.Dispose();
    }

    private static FontFile Parse(string json, string source) =>
        JsonSerializer.Deserialize<FontFile>(json, JsonOptions)
        ?? throw new InvalidDataException($"Не удалось прочитать описание шрифта: {source}");

    private sealed class FontFile
    {
        public string? Texture { get; set; }
        public int Size { get; set; }
        public int LineHeight { get; set; }
        public int Base { get; set; }
        public List<GlyphEntry> Glyphs { get; set; } = new();
    }

    private sealed class GlyphEntry
    {
        public int C { get; set; }
        public int X { get; set; }
        public int Y { get; set; }
        public int W { get; set; }
        public int H { get; set; }
        public int Ox { get; set; }
        public int Oy { get; set; }
        public int Adv { get; set; }
    }
}
