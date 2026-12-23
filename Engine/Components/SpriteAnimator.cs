using System.Text.Json.Nodes;
using Engine.Graphics;
using Engine.Scenes;
using Engine.Serialization;

namespace Engine.Components;

/*
 * Проигрывает анимации из атласа: меняет кадр у SpriteRenderer на том же объекте.
 * Пример:
 *   var animator = hero.AddComponent(new SpriteAnimator { Sheet = sheet });
 *   animator.Add("idle", [0, 1], fps: 2).Add("walk", [4, 5, 6, 7], fps: 10);
 *   animator.Play("walk");
 */
public sealed class SpriteAnimator : Component, ICustomSerialization
{
    private readonly Dictionary<string, SpriteAnimation> _animations = new();
    private SpriteRenderer? _renderer;
    private SpriteAnimation? _current;
    private float _time;
    private int _frameIndex;

    /* Атлас с кадрами. */
    public SpriteSheet? Sheet { get; set; }

    /* Множитель скорости: 2 — вдвое быстрее, 0.5 — вдвое медленнее. */
    public float Speed { get; set; } = 1f;

    /* Какую анимацию включить при старте (удобно для сцен из файла и редактора). */
    public string? PlayOnStart { get; set; }

    /* Добавленные анимации. */
    public IReadOnlyCollection<SpriteAnimation> Animations => _animations.Values;

    /* Имя текущей анимации или null. */
    public string? CurrentAnimation => _current?.Name;

    public bool IsPlaying { get; private set; }

    /* Номер текущего кадра в атласе. */
    public int CurrentFrame => _current is null ? 0 : _current.Frames[_frameIndex];

    /* Неповторяющаяся анимация дошла до конца (в аргументе — её имя). */
    public event Action<string>? Finished;

    public SpriteAnimator Add(SpriteAnimation animation)
    {
        _animations[animation.Name] = animation;
        return this;
    }

    public SpriteAnimator Add(string name, int[] frames, float fps = 10f, bool loop = true) =>
        Add(new SpriteAnimation(name, frames, fps, loop));

    /*
     * Включить анимацию. Если она уже играет — продолжит с того же места (restart = true — с начала).
     */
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
        if (!IsPlaying && !string.IsNullOrEmpty(PlayOnStart) && _animations.ContainsKey(PlayOnStart))
            Play(PlayOnStart);
        ApplyFrame();
    }

    void ICustomSerialization.SaveData(JsonObject data)
    {
        var list = new JsonArray();
        foreach (var animation in _animations.Values)
        {
            list.Add(new JsonObject
            {
                ["name"] = animation.Name,
                ["frames"] = new JsonArray(animation.Frames.Select(f => (JsonNode?)f).ToArray()),
                ["fps"] = animation.Fps,
                ["loop"] = animation.Loop,
            });
        }
        data["animations"] = list;
        // Что играет сейчас — то и включится после загрузки.
        if (IsPlaying && CurrentAnimation is { } current)
            data["PlayOnStart"] = current;
    }

    void ICustomSerialization.LoadData(JsonObject data)
    {
        if (data["animations"] is not JsonArray list)
            return;
        foreach (var node in list)
        {
            if (node is not JsonObject animation)
                continue;
            int[] frames = (animation["frames"] as JsonArray)?.Select(f => f!.GetValue<int>()).ToArray() ?? [];
            if (frames.Length == 0)
                continue;
            Add(animation["name"]?.GetValue<string>() ?? "anim", frames,
                animation["fps"]?.GetValue<float>() ?? 10f, animation["loop"]?.GetValue<bool>() ?? true);
        }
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
