using Engine.Graphics;
using Engine.Scenes;

namespace Engine.Components;

/// <summary>
/// Проигрывает анимации из атласа: меняет кадр у SpriteRenderer на том же объекте.
/// Пример:
///   var animator = hero.AddComponent(new SpriteAnimator { Sheet = sheet });
///   animator.Add("idle", [0, 1], fps: 2).Add("walk", [4, 5, 6, 7], fps: 10);
///   animator.Play("walk");
/// </summary>
public sealed class SpriteAnimator : Component
{
    private readonly Dictionary<string, SpriteAnimation> _animations = new();
    private SpriteRenderer? _renderer;
    private SpriteAnimation? _current;
    private float _time;
    private int _frameIndex;

    /// <summary>Атлас с кадрами.</summary>
    public SpriteSheet? Sheet { get; set; }

    /// <summary>Множитель скорости: 2 — вдвое быстрее, 0.5 — вдвое медленнее.</summary>
    public float Speed { get; set; } = 1f;

    /// <summary>Имя текущей анимации или null.</summary>
    public string? CurrentAnimation => _current?.Name;

    public bool IsPlaying { get; private set; }

    /// <summary>Номер текущего кадра в атласе.</summary>
    public int CurrentFrame => _current is null ? 0 : _current.Frames[_frameIndex];

    /// <summary>Неповторяющаяся анимация дошла до конца (в аргументе — её имя).</summary>
    public event Action<string>? Finished;

    public SpriteAnimator Add(SpriteAnimation animation)
    {
        _animations[animation.Name] = animation;
        return this;
    }

    public SpriteAnimator Add(string name, int[] frames, float fps = 10f, bool loop = true) =>
        Add(new SpriteAnimation(name, frames, fps, loop));

    /// <summary>
    /// Включить анимацию. Если она уже играет — продолжит с того же места (restart = true — с начала).
    /// </summary>
    public void Play(string name, bool restart = false)
    {
        if (!_animations.TryGetValue(name, out var animation))
            throw new ArgumentException($"Нет анимации «{name}». Сначала добавь её через Add.", nameof(name));

        if (_current == animation && IsPlaying && !restart)
            return;

        _current = animation;
        _frameIndex = 0;
        _time = 0f;
        IsPlaying = true;
        ApplyFrame();
    }

    public void Stop() => IsPlaying = false;

    protected internal override void Start()
    {
        _renderer = GetComponent<SpriteRenderer>();
        ApplyFrame();
    }

    protected internal override void Update(float dt)
    {
        if (!IsPlaying || _current is null)
            return;

        _time += dt * Speed;
        float frameDuration = 1f / _current.Fps;
        bool changed = false;

        while (_time >= frameDuration)
        {
            _time -= frameDuration;
            changed = true;
            if (_frameIndex + 1 < _current.Frames.Length)
            {
                _frameIndex++;
            }
            else if (_current.Loop)
            {
                _frameIndex = 0;
            }
            else
            {
                IsPlaying = false;
                Finished?.Invoke(_current.Name);
                break;
            }
        }

        if (changed)
            ApplyFrame();
    }

    private void ApplyFrame()
    {
        if (_renderer is null || Sheet is null || _current is null)
            return;
        _renderer.Texture = Sheet.Texture;
        _renderer.Source = Sheet[_current.Frames[_frameIndex]];
    }
}
