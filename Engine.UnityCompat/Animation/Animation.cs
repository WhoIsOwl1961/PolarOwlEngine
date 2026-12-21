using System;
using System.Collections;
using System.Collections.Generic;

namespace UnityEngine;

public enum PlayMode
{
    StopSameLayer = 0,
    StopAll = 4,
}

public enum QueueMode
{
    CompleteOthers = 0,
    PlayNow = 2,
}

public enum AnimationCullingType
{
    AlwaysAnimate = 0,
    BasedOnRenderers = 1,
}

/// <summary>Состояние клипа в компоненте Animation: время, скорость, зацикливание.</summary>
public sealed class AnimationState
{
    internal AnimationState(AnimationClip clip, string name)
    {
        this.clip = clip;
        this.name = name;
        wrapMode = clip.wrapMode;
    }

    public AnimationClip clip { get; }

    public string name { get; set; }

    /// <summary>Время в секундах от начала клипа.</summary>
    public float time { get; set; }

    public float normalizedTime
    {
        get => length > 0f ? time / length : 0f;
        set => time = value * length;
    }

    public float speed { get; set; } = 1f;

    public float length => clip.length;

    public WrapMode wrapMode { get; set; }

    public bool enabled { get; set; }

    public float weight { get; set; } = 1f;

    public int layer { get; set; }

    internal ClipPlayer Player { get; set; }
}

/// <summary>
/// Старый компонент Animation: клипы по именам, Play/CrossFade/Stop, playAutomatically.
/// Переходы (CrossFade) здесь мгновенные.
/// </summary>
public sealed class Animation : Behaviour, IEnumerable
{
    [NonSerialized] private readonly Dictionary<string, AnimationState> _states = new(StringComparer.Ordinal);
    [NonSerialized] private readonly Queue<string> _queue = new();
    [NonSerialized] private AnimationState _playing;

    /// <summary>Клип по умолчанию (Play() без имени).</summary>
    public AnimationClip clip { get; set; }

    public bool playAutomatically { get; set; } = true;

    public WrapMode wrapMode { get; set; } = WrapMode.Default;

    public bool animatePhysics { get; set; }

    public AnimationCullingType cullingType { get; set; }

    public bool isPlaying => _playing is { enabled: true };

    public AnimationState this[string name] => _states.TryGetValue(name, out var state) ? state : null;

    public void AddClip(AnimationClip clip, string newName)
    {
        if (clip is null)
            return;
        _states[newName] = new AnimationState(clip, newName);
    }

    public void AddClip(AnimationClip clip, string newName, int firstFrame, int lastFrame, bool addLoopFrame = false) =>
        AddClip(clip, newName);

    public void RemoveClip(string clipName) => _states.Remove(clipName);

    public void RemoveClip(AnimationClip clip)
    {
        foreach (var pair in new List<KeyValuePair<string, AnimationState>>(_states))
        {
            if (ReferenceEquals(pair.Value.clip, clip))
                _states.Remove(pair.Key);
        }
    }

    public AnimationClip GetClip(string name) => this[name]?.clip;

    public int GetClipCount() => _states.Count;

    public bool Play() => Play(PlayMode.StopSameLayer);

    public bool Play(PlayMode mode)
    {
        if (clip is null)
            return false;
        if (!_states.ContainsKey(clip.name))
            AddClip(clip, clip.name);
        return Play(clip.name, mode);
    }

    /// <summary>Играть клип с начала.</summary>
    public bool Play(string animation, PlayMode mode = PlayMode.StopSameLayer)
    {
        if (animation is null || !_states.TryGetValue(animation, out var state))
        {
            Debug.LogWarning($"Animation.Play: клипа «{animation}» нет (добавь его через AddClip).");
            return false;
        }
        if (_playing is not null && !ReferenceEquals(_playing, state))
            _playing.enabled = false;
        _queue.Clear();
        state.time = 0f;
        state.enabled = true;
        _playing = state;
        state.Player ??= new ClipPlayer(state.clip, gameObject);
        state.Player.Sample(0f);
        state.Player.FireEvents(-1f, 0f, state);
        return true;
    }

    /// <summary>Плавный переход (здесь — сразу).</summary>
    public void CrossFade(string animation, float fadeLength = 0.3f, PlayMode mode = PlayMode.StopSameLayer) => Play(animation, mode);

    public void Blend(string animation, float targetWeight = 1f, float fadeLength = 0.3f) => Play(animation);

    /// <summary>Сыграть после текущего.</summary>
    public AnimationState PlayQueued(string animation, QueueMode queue = QueueMode.CompleteOthers, PlayMode mode = PlayMode.StopSameLayer)
    {
        if (queue == QueueMode.PlayNow || !isPlaying)
        {
            Play(animation, mode);
            return this[animation];
        }
        _queue.Enqueue(animation);
        return this[animation];
    }

    public AnimationState CrossFadeQueued(string animation, float fadeLength = 0.3f, QueueMode queue = QueueMode.CompleteOthers,
        PlayMode mode = PlayMode.StopSameLayer) => PlayQueued(animation, queue, mode);

    public void Stop()
    {
        if (_playing is not null)
            _playing.enabled = false;
        _playing = null;
        _queue.Clear();
    }

    public void Stop(string name)
    {
        if (_playing is not null && _playing.name == name)
            Stop();
    }

    public void Rewind()
    {
        if (_playing is not null)
            _playing.time = 0f;
    }

    public void Rewind(string name)
    {
        if (this[name] is { } state)
            state.time = 0f;
    }

    /// <summary>Применить текущую позу сейчас.</summary>
    public void Sample() => _playing?.Player?.Sample(ClipPlayer.WrapTime(_playing.clip, _playing.time, wrapMode));

    public bool IsPlaying(string name) => _playing is { enabled: true } state && state.name == name;

    public IEnumerator GetEnumerator() => new List<AnimationState>(_states.Values).GetEnumerator();

    protected internal override void Start()
    {
        if (playAutomatically && clip is not null && !isPlaying)
            Play();
    }

    protected internal override void Update(float dt)
    {
        UnityRuntime.Tick();
        var state = _playing;
        if (state is null || !state.enabled || !enabled)
            return;
        var player = state.Player ??= new ClipPlayer(state.clip, gameObject);
        float length = state.length;
        float previous = state.time;
        state.time += Time.deltaTime * state.speed;

        var mode = state.wrapMode == WrapMode.Default
            ? (wrapMode == WrapMode.Default ? WrapMode.Once : wrapMode)
            : state.wrapMode;
        bool loops = mode is WrapMode.Loop or WrapMode.PingPong;
        FireEvents(player, previous, state.time, length, loops, state);
        if (!enabled || !ReferenceEquals(_playing, state))
            return; // событие клипа переключило анимацию

        if (!loops && length > 0f && state.time >= length)
        {
            player.Sample(length);
            if (mode == WrapMode.ClampForever)
                return;
            state.enabled = false;
            _playing = null;
            if (_queue.Count > 0)
                Play(_queue.Dequeue());
            return;
        }
        float time = mode == WrapMode.PingPong ? Mathf.PingPong(state.time, length) : length > 0f ? Mathf.Repeat(state.time, length) : 0f;
        player.Sample(loops ? time : Mathf.Min(state.time, length));
    }

    /// <summary>События между previous и current с учётом зацикливания.</summary>
    internal static void FireEvents(ClipPlayer player, float previous, float current, float length, bool loops, AnimationState state)
    {
        if (current <= previous)
            return;
        if (!loops || length <= 0f)
        {
            player.FireEvents(previous, current, state);
            return;
        }
        float from = Mathf.Repeat(previous, length);
        float span = current - previous;
        while (span > 0f)
        {
            float to = MathF.Min(length, from + span);
            player.FireEvents(from, to, state);
            span -= to - from;
            from = -0.0001f; // следующий круг: событие в 0 тоже сработает
            if (span > 0f)
                span += 0.0001f;
            if (span > length * 8f)
                break; // огромный шаг — не крутим десятки кругов
        }
    }
}
