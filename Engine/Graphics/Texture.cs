using System.Runtime.InteropServices;
using Brutal.OpenGlApi;
using Brutal.StbApi;

namespace Engine.Graphics;

/// <summary>
/// Текстура в видеопамяти (RGBA, 8 бит на канал).
/// Создаётся только после запуска игры (в Load и позже), потому что нужен контекст OpenGL.
/// </summary>
public sealed class Texture : IDisposable
{
    private readonly GlTexture[] _handle = new GlTexture[1];
    private bool _disposed;
    internal static long LiveBytes;

    private Texture(int width, int height)
    {
        Width = width;
        Height = height;
    }

    /// <summary>
    /// Откуда ресурс: ключ в Content (например, "texture|player.png|True").
    /// По нему сцены и префабы в JSON ссылаются на ресурс. null — создан кодом не через Content.
    /// </summary>
    public string? AssetKey { get; internal set; }

    public int Width { get; }

    public int Height { get; }

    /// <summary>
    /// Загрузить PNG (или JPG, BMP, TGA — всё, что понимает stb_image).
    /// pixelArt = true: без сглаживания при увеличении (чёткие пиксели).
    /// </summary>
    public static Texture Load(string path, bool pixelArt = false)
    {
        if (!File.Exists(path))
            throw new FileNotFoundException($"Текстура не найдена: {path}", path);

        using var image = DecodeFile(path);
        return FromStbImage(image, pixelArt);
    }

    /// <summary>
    /// Загрузить картинку из байтов файла (PNG, JPG...) — например, из ресурса внутри .dll или из архива.
    /// </summary>
    public static Texture LoadFromMemory(ReadOnlySpan<byte> fileBytes, bool pixelArt = false)
    {
        using var image = DecodeMemory(fileBytes);
        return FromStbImage(image, pixelArt);
    }

    private static StbImage8 DecodeFile(string path)
    {
        // Файловый вызов STB сам читает данные; эти две части API не разделяет.
        using var profile = CpuProfiler.Scope("Asset.Texture.STB.FileReadDecode");
        return Stb.Load(path);
    }

    private static StbImage8 DecodeMemory(ReadOnlySpan<byte> fileBytes)
    {
        using var profile = CpuProfiler.Scope("Asset.Texture.STB.DecodeMemory");
        return Stb.LoadFromMemory(fileBytes, 0);
    }

    /// <summary>Пиксели картинки RGBA без создания текстуры (например, для значка окна).</summary>
    internal static byte[] LoadRgba(string path, out int width, out int height)
    {
        using var image = DecodeFile(path);
        width = checked((int)image.Width);
        height = checked((int)image.Height);
        return ToRgba(image, width, height);
    }

    private static byte[] ToRgba(StbImage8 image, int width, int height)
    {
        using var profile = CpuProfiler.Scope("Asset.Texture.CopyOrConvertRGBA");
        int pixels = RgbaByteCount(width, height) / 4;
        int channels = (int)image.Channels;
        return channels switch
        {
            4 => MemoryMarshal.AsBytes(image.AsSpan<global::Brutal.Numerics.byte4>()).ToArray(),
            3 => ExpandToRgba(MemoryMarshal.AsBytes(image.AsSpan<global::Brutal.Numerics.byte3>()), pixels, 3),
            _ => throw new NotSupportedException(
                $"Картинка с {channels} каналами пока не поддерживается. Сохрани её как PNG RGBA (32 бита)."),
        };
    }

    private static Texture FromStbImage(StbImage8 image, bool pixelArt)
    {
        int width = checked((int)image.Width);
        int height = checked((int)image.Height);
        if (image.Channels == 4)
        {
            _ = RgbaByteCount(width, height);
            // Синхронная загрузка успевает прочитать пиксели до освобождения буфера STB.
            return FromPixels(MemoryMarshal.AsBytes(image.AsSpan<global::Brutal.Numerics.byte4>()),
                width, height, pixelArt);
        }
        return FromPixels(ToRgba(image, width, height), width, height, pixelArt);
    }

    /// <summary>Создать текстуру из массива RGBA (width * height * 4 байт, строки сверху вниз).</summary>
    public static Texture FromPixels(ReadOnlySpan<byte> rgba, int width, int height, bool pixelArt = false)
    {
        int bytes = RgbaByteCount(width, height);
        if (rgba.Length < bytes)
            throw new ArgumentException("Нужно width * height * 4 байт (RGBA).", nameof(rgba));

        // Время передачи в драйвер на CPU, не длительность работы GPU.
        using var profile = CpuProfiler.Scope("Asset.Texture.GLUpload");
        ValidateGpuSize(width, height);
        var texture = new Texture(width, height);
        try { texture.Upload(rgba[..bytes], pixelArt); }
        catch
        {
            if (texture._handle[0].Id != 0)
                OpenGl.DeleteTextures(texture._handle);
            throw;
        }
        Interlocked.Add(ref LiveBytes, bytes);
        return texture;
    }

    // Сначала проверяем в безопасном managed коде, до выделения массива и native upload.
    internal static int RgbaByteCount(int width, int height)
    {
        if (width <= 0)
            throw new ArgumentOutOfRangeException(nameof(width));
        if (height <= 0 || (long)width * height > Array.MaxLength / 4)
            throw new ArgumentOutOfRangeException(nameof(height), "Размер RGBA-текстуры слишком большой.");
        return checked(width * height * 4);
    }

    private static unsafe void ValidateGpuSize(int width, int height)
    {
        int maximum = 0;
        OpenGl.Native.glGetIntegerv(0x0D33, &maximum); // GL_MAX_TEXTURE_SIZE
        if (maximum <= 0 || width > maximum || height > maximum)
            throw new ArgumentOutOfRangeException(nameof(width), $"Размер текстуры превышает лимит GPU ({maximum}).");
    }

    /// <summary>Сплошной цвет. Белый 1×1 удобно растягивать в прямоугольники любого цвета.</summary>
    public static Texture CreateSolid(Color color, int width = 1, int height = 1)
    {
        var pixels = new byte[RgbaByteCount(width, height)];
        for (int i = 0; i < pixels.Length; i += 4)
            WritePixel(pixels, i, color, 1f);
        return FromPixels(pixels, width, height, pixelArt: true);
    }

    /// <summary>Круг со сглаженным краем. Рисуй его белым и тонируй цветом при отрисовке.</summary>
    public static Texture CreateCircle(int diameter, Color color)
    {
        var pixels = new byte[RgbaByteCount(diameter, diameter)];
        float radius = diameter / 2f;
        for (int y = 0; y < diameter; y++)
        {
            for (int x = 0; x < diameter; x++)
            {
                float dx = x + 0.5f - radius;
                float dy = y + 0.5f - radius;
                float coverage = Math.Clamp(radius - MathF.Sqrt(dx * dx + dy * dy), 0f, 1f);
                WritePixel(pixels, (y * diameter + x) * 4, color, coverage);
            }
        }
        return FromPixels(pixels, diameter, diameter);
    }

    /// <summary>
    /// Белый прямоугольник со скруглёнными углами радиусом radius пикселей (сторона 2·radius + 2).
    /// Рисуется через SpriteBatch.DrawNineSlice с border = radius: углы не растягиваются.
    /// </summary>
    public static Texture CreateRoundedRect(int radius)
    {
        radius = Math.Max(1, radius);
        int size = checked(radius * 2 + 2);
        var pixels = new byte[RgbaByteCount(size, size)];
        float half = size / 2f;
        float inner = half - radius; // полуразмер прямой части
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                // Расстояние до скруглённого прямоугольника (SDF): < 0 внутри, > 0 снаружи.
                float qx = MathF.Abs(x + 0.5f - half) - inner;
                float qy = MathF.Abs(y + 0.5f - half) - inner;
                float outside = MathF.Sqrt(MathF.Max(qx, 0f) * MathF.Max(qx, 0f) + MathF.Max(qy, 0f) * MathF.Max(qy, 0f));
                float distance = outside + MathF.Min(MathF.Max(qx, qy), 0f) - radius;
                float coverage = Math.Clamp(0.5f - distance, 0f, 1f);
                WritePixel(pixels, (y * size + x) * 4, Color.White, coverage);
            }
        }
        return FromPixels(pixels, size, size);
    }

    /// <summary>Шахматная клетка: удобна как заглушка для тайлов.</summary>
    public static Texture CreateChecker(int size, int cells, Color a, Color b)
    {
        var pixels = new byte[RgbaByteCount(size, size)];
        int cell = Math.Max(1, size / Math.Max(1, cells));
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                bool even = ((x / cell) + (y / cell)) % 2 == 0;
                WritePixel(pixels, (y * size + x) * 4, even ? a : b, 1f);
            }
        }
        return FromPixels(pixels, size, size, pixelArt: true);
    }

    internal void Bind()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        OpenGl.BindTexture(OpenGl.GL_TEXTURE_2D, _handle[0].Id);
    }

    /// <summary>Номер текстуры OpenGL (редактор показывает её в ImGui).</summary>
    internal uint GlId => _handle[0].Id;

    /// <summary>Сменить сглаживание: nearest = true — чёткие пиксели (Unity: FilterMode.Point).</summary>
    internal void SetFilter(bool nearest)
    {
        if (_disposed)
            return;
        Bind();
        int filter = (int)(nearest ? OpenGl.GL_NEAREST : OpenGl.GL_LINEAR);
        OpenGl.TexParameterFloat(OpenGl.GL_TEXTURE_2D, OpenGl.GL_TEXTURE_MIN_FILTER, filter);
        OpenGl.TexParameterFloat(OpenGl.GL_TEXTURE_2D, OpenGl.GL_TEXTURE_MAG_FILTER, filter);
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        Interlocked.Add(ref LiveBytes, -4L * Width * Height);
        OpenGl.DeleteTextures(_handle);
        _handle[0] = default;
    }

    private unsafe void Upload(ReadOnlySpan<byte> rgba, bool pixelArt)
    {
        OpenGl.GenTextures(_handle);
        Bind();

        fixed (byte* data = rgba)
        {
            OpenGl.TexImage2D(OpenGl.GL_TEXTURE_2D, 0, (int)OpenGl.GL_RGBA8, Width, Height, 0,
                OpenGl.GL_RGBA, OpenGl.GL_UNSIGNED_BYTE, data);
        }

        // У TexParameterFloat в BRUTAL есть перегрузка с int: она вызывает glTexParameteri.
        int filter = (int)(pixelArt ? OpenGl.GL_NEAREST : OpenGl.GL_LINEAR);
        int clamp = (int)OpenGl.GL_CLAMP_TO_EDGE;
        OpenGl.TexParameterFloat(OpenGl.GL_TEXTURE_2D, OpenGl.GL_TEXTURE_MAX_LEVEL, 0);
        OpenGl.TexParameterFloat(OpenGl.GL_TEXTURE_2D, OpenGl.GL_TEXTURE_MIN_FILTER, filter);
        OpenGl.TexParameterFloat(OpenGl.GL_TEXTURE_2D, OpenGl.GL_TEXTURE_MAG_FILTER, filter);
        OpenGl.TexParameterFloat(OpenGl.GL_TEXTURE_2D, OpenGl.GL_TEXTURE_WRAP_S, clamp);
        OpenGl.TexParameterFloat(OpenGl.GL_TEXTURE_2D, OpenGl.GL_TEXTURE_WRAP_T, clamp);
    }

    private static void WritePixel(byte[] pixels, int offset, Color color, float coverage)
    {
        pixels[offset] = ToByte(color.R);
        pixels[offset + 1] = ToByte(color.G);
        pixels[offset + 2] = ToByte(color.B);
        pixels[offset + 3] = ToByte(color.A * coverage);
    }

    private static byte ToByte(float value) => (byte)Math.Clamp((int)MathF.Round(value * 255f), 0, 255);

    private static byte[] ExpandToRgba(ReadOnlySpan<byte> source, int pixelCount, int channels)
    {
        var result = new byte[checked(pixelCount * 4)];
        for (int i = 0; i < pixelCount; i++)
        {
            int s = i * channels;
            int d = i * 4;
            switch (channels)
            {
                case 1: // серый
                    result[d] = result[d + 1] = result[d + 2] = source[s];
                    result[d + 3] = 255;
                    break;
                case 2: // серый + прозрачность
                    result[d] = result[d + 1] = result[d + 2] = source[s];
                    result[d + 3] = source[s + 1];
                    break;
                case 3: // RGB без прозрачности
                    result[d] = source[s];
                    result[d + 1] = source[s + 1];
                    result[d + 2] = source[s + 2];
                    result[d + 3] = 255;
                    break;
                default:
                    throw new NotSupportedException($"Неподдерживаемое число каналов: {channels}");
            }
        }
        return result;
    }
}
