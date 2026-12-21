using System;
using Engine.Audio;

namespace UnityEngine;

/// <summary>
/// Источник звука как в Unity: clip, volume, pitch, loop, Play/Stop/Pause, PlayOneShot.
/// Звук в 2D: без затухания по расстоянию. Громкость SFX игры (Game.Audio.SfxVolume) тоже учитывается.
/// </summary>
public sealed class AudioSource : Behaviour
{
    [NonSerialized] private SoundInstance _instance;
    [NonSerialized] private SoundEffect _instanceSound;
    private float _volume = 1f;
    private float _pitch = 1f;
    private float _panStereo;
    private bool _loop;
    private bool _mute;

    public AudioClip clip { get; set; }

    /// <summary>Громкость 0..1.</summary>
    public float volume
    {
        get => _volume;
        set
        {
            _volume = Mathf.Clamp01(value);
            ApplySettings();
        }
    }

    /// <summary>Высота (скорость): 1 — как есть, 2 — на октаву выше.</summary>
    public float pitch
    {
        get => _pitch;
        set
        {
            _pitch = value;
            ApplySettings();
        }
    }

    /// <summary>Панорама -1 (лево) … 1 (право).</summary>
    public float panStereo
    {
        get => _panStereo;
        set
        {
            _panStereo = Mathf.Clamp(value, -1f, 1f);
            ApplySettings();
        }
    }

    public bool loop
    {
        get => _loop;
        set
        {
            _loop = value;
            ApplySettings();
        }
    }

    public bool mute
    {
        get => _mute;
        set
        {
            _mute = value;
            ApplySettings();
        }
    }

    /// <summary>Играть clip сам при старте (как в Unity: включено по умолчанию).</summary>
    public bool playOnAwake { get; set; } = true;

    public float spatialBlend { get; set; }

    public int priority { get; set; } = 128;

    public bool isPlaying => _instance is { IsPlaying: true };

    private AudioSystem Audio => UnityRuntime.Game?.Audio;

    protected internal override void Start()
    {
        if (playOnAwake && clip is not null)
            Play();
    }

    /// <summary>Играть clip с начала.</summary>
    public void Play()
    {
        var audio = Audio;
        if (audio is null || clip is null)
            return;
        var sound = clip.GetSound(audio);
        if (sound is null)
            return;
        if (_instance is null || !ReferenceEquals(_instanceSound, sound))
        {
            _instance?.Dispose();
            _instance = audio.CreateInstance(sound);
            _instanceSound = sound;
        }
        else
        {
            _instance.Stop();
        }
        ApplySettings();
        _instance.Play();
    }

    public void PlayDelayed(float delay) => Play();

    public void Stop() => _instance?.Stop();

    public void Pause() => _instance?.Pause();

    public void UnPause()
    {
        if (_instance is { IsPaused: true })
            _instance.Play();
    }

    /// <summary>Сыграть звук поверх (не прерывая clip). volumeScale умножается на volume.</summary>
    public void PlayOneShot(AudioClip clip, float volumeScale = 1f)
    {
        var audio = Audio;
        if (audio is null || clip is null || _mute)
            return;
        var sound = clip.GetSound(audio);
        if (sound is not null)
            audio.Play(sound, _volume * volumeScale, _pitch, _panStereo);
    }

    /// <summary>Сыграть звук без источника.</summary>
    public static void PlayClipAtPoint(AudioClip clip, Vector3 position, float volume = 1f)
    {
        var audio = UnityRuntime.Game?.Audio;
        if (audio is null || clip is null)
            return;
        var sound = clip.GetSound(audio);
        if (sound is not null)
            audio.Play(sound, volume);
    }

    protected internal override void OnDestroy()
    {
        _instance?.Dispose();
        _instance = null;
        _instanceSound = null;
    }

    private void ApplySettings()
    {
        if (_instance is null)
            return;
        _instance.Volume = _mute ? 0f : _volume;
        _instance.Pitch = _pitch;
        _instance.Pan = _panStereo;
        _instance.Loop = _loop;
    }
}
