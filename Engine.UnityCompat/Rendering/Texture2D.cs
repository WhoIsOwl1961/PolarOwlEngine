using System;
using EngineTexture = Engine.Graphics.Texture;

namespace UnityEngine;

/// <summary>Сглаживание текстуры.</summary>
public enum FilterMode
{
    /// <summary>Чёткие пиксели (пиксель-арт).</summary>
    Point = 0,

    /// <summary>Сглаживание.</summary>
    Bilinear = 1,

    Trilinear = 2,
}

public enum TextureWrapMode
{
    Repeat = 0,
    Clamp = 1,
    Mirror = 2,
    MirrorOnce = 3,
}

public enum TextureFormat
{
    Alpha8 = 1,
    RGB24 = 3,
    RGBA32 = 4,
    ARGB32 = 5,
}

/// <summary>Основа текстур.</summary>
public abstract class Texture : Object
{
    private FilterMode _filterMode = FilterMode.Bilinear;

    public abstract int width { get; }

    public abstract int height { get; }

    /// <summary>Point — чёткие пиксели, Bilinear — сглаживание.</summary>
    public FilterMode filterMode
    {
        get => _filterMode;
        set
        {
            _filterMode = value;
            OnFilterModeChanged();
        }
    }

    /// <summary>Повтор за краем (здесь только хранится: текстуры движка всегда Clamp).</summary>
    public TextureWrapMode wrapMode { get; set; } = TextureWrapMode.Clamp;

    public int anisoLevel { get; set; } = 1;

    public float mipMapBias { get; set; }

    internal virtual void OnFilterModeChanged()
    {
    }
}

/// <summary>
/// 2D-текстура как в Unity. Из Resources.Load&lt;Texture2D&gt;(...) или new Texture2D(w, h) + SetPixel + Apply().
/// Пиксели считаются снизу вверх (y = 0 — нижняя строка), как в Unity.
/// </summary>
public sealed class Texture2D : Texture
{
    private static readonly System.Collections.Generic.HashSet<Texture2D> s_ownedTextures = new();
    private EngineTexture _native;
    private Color32[] _pixels;
    private bool _ownsNative;
    private int _width;
    private int _height;
    private bool _dirty;

    public Texture2D(int width, int height)
        : this(width, height, TextureFormat.RGBA32, false)
    {
    }

    public Texture2D(int width, int height, TextureFormat textureFormat, bool mipChain)
    {
        int count = EngineTexture.RgbaByteCount(width, height) / 4;
        _width = width;
        _height = height;
        _pixels = new Color32[count];
        _ownsNative = true;
        _dirty = true;
        format = textureFormat;
        name = "Texture2D";
    }

    /// <summary>Обёртка над готовой текстурой движка (не читается на процессоре).</summary>
    public Texture2D(EngineTexture native, string name = null)
    {
        _native = native ?? throw new ArgumentNullException(nameof(native));
        _width = native.Width;
        _height = native.Height;
        format = TextureFormat.RGBA32;
        this.name = name ?? native.AssetKey ?? "Texture2D";
    }

    public override int width => _width;

    public override int height => _height;

    public TextureFormat format { get; }

    public int mipmapCount => 1;

    /// <summary>Можно ли читать пиксели (GetPixel) — у текстур из файла нельзя.</summary>
    public bool isReadable => _pixels is not null;

    public Vector2 texelSize => new(1f / _width, 1f / _height);

    /// <summary>Текстура движка (для своего рисования через SpriteBatch). Не забудь Apply() после SetPixel.</summary>
    public EngineTexture NativeTexture
    {
        get
        {
            if (_dirty)
                Apply();
            return _native;
        }
    }

    public void SetPixel(int x, int y, Color color)
    {
        RequireWritable();
        if ((uint)x >= (uint)_width || (uint)y >= (uint)_height)
            return;
        _pixels[y * _width + x] = color;
    }

    public Color GetPixel(int x, int y)
    {
        RequireReadable();
        x = Math.Clamp(x, 0, _width - 1);
        y = Math.Clamp(y, 0, _height - 1);
        return _pixels[y * _width + x];
    }

    /// <summary>Цвет в точке (u, v в 0..1), без сглаживания.</summary>
    public Color GetPixelBilinear(float u, float v) =>
        GetPixel((int)(Mathf.Repeat(u, 1f) * _width), (int)(Mathf.Repeat(v, 1f) * _height));

    public void SetPixels(Color[] colors)
    {
        RequireWritable();
        int count = Math.Min(colors.Length, _pixels.Length);
        for (int i = 0; i < count; i++)
            _pixels[i] = colors[i];
    }

    public void SetPixels(int x, int y, int blockWidth, int blockHeight, Color[] colors)
    {
        RequireWritable();
        for (int row = 0; row < blockHeight; row++)
        {
            for (int column = 0; column < blockWidth; column++)
            {
                int index = row * blockWidth + column;
                if (index < colors.Length)
                    SetPixel(x + column, y + row, colors[index]);
            }
        }
    }

    public void SetPixels32(Color32[] colors)
    {
        RequireWritable();
        Array.Copy(colors, _pixels, Math.Min(colors.Length, _pixels.Length));
    }

    public Color[] GetPixels()
    {
        RequireReadable();
        var result = new Color[_pixels.Length];
        for (int i = 0; i < result.Length; i++)
            result[i] = _pixels[i];
        return result;
    }

    public Color32[] GetPixels32()
    {
        RequireReadable();
        return (Color32[])_pixels.Clone();
    }

    /// <summary>Залить всю текстуру одним цветом (удобно для генерации).</summary>
    public void Fill(Color color)
    {
        RequireWritable();
        Array.Fill(_pixels, (Color32)color);
    }

    /// <summary>Отправить пиксели в видеокарту.</summary>
    public void Apply(bool updateMipmaps = true, bool makeNoLongerReadable = false)
    {
        if (_pixels is null)
            return;
        var rgba = new byte[EngineTexture.RgbaByteCount(_width, _height)];
        for (int row = 0; row < _height; row++)
        {
            int sourceRow = _height - 1 - row; // в движке строки сверху вниз
            for (int x = 0; x < _width; x++)
            {
                var pixel = _pixels[sourceRow * _width + x];
                int offset = (row * _width + x) * 4;
                rgba[offset] = pixel.r;
                rgba[offset + 1] = pixel.g;
                rgba[offset + 2] = pixel.b;
                rgba[offset + 3] = pixel.a;
            }
        }
        var old = _native;
        _native = EngineTexture.FromPixels(rgba, _width, _height, pixelArt: filterMode == FilterMode.Point);
        if (_ownsNative)
        {
            s_ownedTextures.Add(this);
            old?.Dispose();
        }
        _dirty = false;
        if (makeNoLongerReadable)
            _pixels = null;
    }

    /// <summary>Загрузить PNG/JPG из байтов (как ImageConversion.LoadImage).</summary>
    public bool LoadImage(byte[] data, bool markNonReadable = false)
    {
        try
        {
            var texture = EngineTexture.LoadFromMemory(data, pixelArt: filterMode == FilterMode.Point);
            if (_ownsNative)
                _native?.Dispose();
            _native = texture;
            _ownsNative = true;
            s_ownedTextures.Add(this);
            _width = texture.Width;
            _height = texture.Height;
            _pixels = null;
            _dirty = false;
            return true;
        }
        catch (Exception exception)
        {
            Debug.LogError("Texture2D.LoadImage: " + exception.Message);
            return false;
        }
    }

    internal override void OnFilterModeChanged() => _native?.SetFilter(filterMode == FilterMode.Point);

    internal override void ReleaseAsset()
    {
        s_ownedTextures.Remove(this);
        if (_ownsNative)
            _native?.Dispose();
        _native = null;
        _pixels = null;
    }

    internal static void ReleaseOwnedTextures()
    {
        foreach (var texture in System.Linq.Enumerable.ToArray(s_ownedTextures))
        {
            try { texture.DestroyAsset(); }
            catch (Exception exception) { Debug.LogException(exception); }
        }
        s_ownedTextures.Clear();
    }

    internal override Object CloneAsset()
    {
        if (_pixels is null)
            return new Texture2D(_native, name) { filterMode = filterMode };
        var copy = new Texture2D(_width, _height, format, false) { filterMode = filterMode, name = name };
        copy.SetPixels32(_pixels);
        return copy;
    }

    private void RequireReadable()
    {
        if (_pixels is null)
            throw new InvalidOperationException(
                $"Texture '{name}' is not readable: пиксели текстуры из файла на процессоре не хранятся.");
    }

    private void RequireWritable()
    {
        RequireReadable();
        _dirty = true; // NativeTexture сам вызовет Apply перед отрисовкой
    }
}
