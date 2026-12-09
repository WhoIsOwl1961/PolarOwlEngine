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

    private Texture(int width, int height)
    {
        Width = width;
        Height = height;
    }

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

        using var image = Stb.Load(path);
        return FromStbImage(image, pixelArt);
    }

    /// <summary>
    /// Загрузить картинку из байтов файла (PNG, JPG...) — например, из ресурса внутри .dll или из архива.
    /// </summary>
    public static Texture LoadFromMemory(ReadOnlySpan<byte> fileBytes, bool pixelArt = false)
    {
        using var image = Stb.LoadFromMemory(fileBytes, 0);
        return FromStbImage(image, pixelArt);
    }

    private static Texture FromStbImage(StbImage8 image, bool pixelArt)
    {
        int width = (int)image.Width;
        int height = (int)image.Height;
        int channels = (int)image.Channels;

        // AsSpan<T> в BRUTAL принимает только векторные типы (byte3, byte4), поэтому
        // читаем пиксели как векторы и переводим в байты через MemoryMarshal.AsBytes.
        byte[] rgba = channels switch
        {
            4 => MemoryMarshal.AsBytes(image.AsSpan<global::Brutal.Numerics.byte4>()).ToArray(),
            3 => ExpandToRgba(MemoryMarshal.AsBytes(image.AsSpan<global::Brutal.Numerics.byte3>()), width * height, 3),
            _ => throw new NotSupportedException(
                $"Картинка с {channels} каналами пока не поддерживается. Сохрани её как PNG RGBA (32 бита)."),
        };

        return FromPixels(rgba, width, height, pixelArt);
    }

    /// <summary>Создать текстуру из массива RGBA (width * height * 4 байт, строки сверху вниз).</summary>
    public static Texture FromPixels(ReadOnlySpan<byte> rgba, int width, int height, bool pixelArt = false)
    {
        if (width <= 0 || height <= 0)
            throw new ArgumentOutOfRangeException(nameof(width), "Размер текстуры должен быть больше нуля.");
        if (rgba.Length < width * height * 4)
            throw new ArgumentException("Нужно width * height * 4 байт (RGBA).", nameof(rgba));

        var texture = new Texture(width, height);
        texture.Upload(rgba, pixelArt);
        return texture;
    }

    /// <summary>Сплошной цвет. Белый 1×1 удобно растягивать в прямоугольники любого цвета.</summary>
    public static Texture CreateSolid(Color color, int width = 1, int height = 1)
    {
        var pixels = new byte[width * height * 4];
        for (int i = 0; i < pixels.Length; i += 4)
            WritePixel(pixels, i, color, 1f);
        return FromPixels(pixels, width, height, pixelArt: true);
    }

    /// <summary>Круг со сглаженным краем. Рисуй его белым и тонируй цветом при отрисовке.</summary>
    public static Texture CreateCircle(int diameter, Color color)
    {
        var pixels = new byte[diameter * diameter * 4];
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
        int size = radius * 2 + 2;
        var pixels = new byte[size * size * 4];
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
        var pixels = new byte[size * size * 4];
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

    internal void Bind() => OpenGl.BindTexture(OpenGl.GL_TEXTURE_2D, _handle[0].Id);

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        OpenGl.DeleteTextures(_handle);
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
        var result = new byte[pixelCount * 4];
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
