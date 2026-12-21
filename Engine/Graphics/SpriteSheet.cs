namespace Engine.Graphics;

/// <summary>
/// Атлас (спрайт-лист): одна текстура, нарезанная на кадры.
/// Кадры нумеруются слева направо, сверху вниз, начиная с 0.
/// </summary>
public sealed class SpriteSheet
{
    private readonly RectInt[] _frames;

    public SpriteSheet(Texture texture, IEnumerable<RectInt> frames)
    {
        Texture = texture;
        _frames = frames.ToArray();
        if (_frames.Length == 0)
            throw new ArgumentException("В атласе должен быть хотя бы один кадр.", nameof(frames));
    }

    /// <summary>
    /// Откуда ресурс: ключ в Content (например, "texture|player.png|True").
    /// По нему сцены и префабы в JSON ссылаются на ресурс. null — создан кодом не через Content.
    /// </summary>
    public string? AssetKey { get; internal set; }

    public Texture Texture { get; }

    public int FrameCount => _frames.Length;

    public RectInt this[int index] => _frames[index];

    public IReadOnlyList<RectInt> Frames => _frames;

    /// <summary>
    /// Нарезать текстуру сеткой одинаковых кадров.
    /// margin — отступ от края текстуры, spacing — промежуток между кадрами (в пикселях).
    /// </summary>
    public static SpriteSheet FromGrid(Texture texture, int frameWidth, int frameHeight, int margin = 0, int spacing = 0)
    {
        if (frameWidth <= 0 || frameHeight <= 0)
            throw new ArgumentOutOfRangeException(nameof(frameWidth), "Размер кадра должен быть больше нуля.");

        var frames = new List<RectInt>();
        for (int y = margin; y + frameHeight <= texture.Height - margin; y += frameHeight + spacing)
        {
            for (int x = margin; x + frameWidth <= texture.Width - margin; x += frameWidth + spacing)
                frames.Add(new RectInt(x, y, frameWidth, frameHeight));
        }
        return new SpriteSheet(texture, frames);
    }
}

/// <summary>
/// Анимация: последовательность кадров атласа с заданной скоростью.
/// </summary>
public sealed class SpriteAnimation
{
    public SpriteAnimation(string name, int[] frames, float fps = 10f, bool loop = true)
    {
        if (frames.Length == 0)
            throw new ArgumentException("В анимации должен быть хотя бы один кадр.", nameof(frames));
        if (fps <= 0f)
            throw new ArgumentOutOfRangeException(nameof(fps), "Скорость анимации должна быть больше нуля.");
        Name = name;
        Frames = frames;
        Fps = fps;
        Loop = loop;
    }

    public string Name { get; }

    /// <summary>Номера кадров в атласе по порядку.</summary>
    public int[] Frames { get; }

    /// <summary>Кадров в секунду.</summary>
    public float Fps { get; }

    /// <summary>Повторять по кругу или остановиться на последнем кадре.</summary>
    public bool Loop { get; }

    /// <summary>Длительность одного прохода в секундах.</summary>
    public float Duration => Frames.Length / Fps;
}
