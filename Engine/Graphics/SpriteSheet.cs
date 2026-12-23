namespace Engine.Graphics;

/*
 * Атлас (спрайт-лист): одна текстура, нарезанная на кадры.
 * Кадры нумеруются слева направо, сверху вниз, начиная с 0.
 */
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

    /*
     * Откуда ресурс: ключ в Content (например, "texture|player.png|True").
     * По нему сцены и префабы в JSON ссылаются на ресурс. null — создан кодом не через Content.
     */
    public string? AssetKey { get; internal set; }

    public Texture Texture { get; }

    public int FrameCount => _frames.Length;

    public RectInt this[int index] => _frames[index];

    public IReadOnlyList<RectInt> Frames => _frames;

    /*
     * Нарезать текстуру сеткой одинаковых кадров.
     * margin — отступ от края текстуры, spacing — промежуток между кадрами (в пикселях).
     */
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

/*
 * Анимация: последовательность кадров атласа с заданной скоростью.
 */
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

    /* Номера кадров в атласе по порядку. */
    public int[] Frames { get; }

    /* Кадров в секунду. */
    public float Fps { get; }

    /* Повторять по кругу или остановиться на последнем кадре. */
    public bool Loop { get; }

    /* Длительность одного прохода в секундах. */
    public float Duration => Frames.Length / Fps;
}
