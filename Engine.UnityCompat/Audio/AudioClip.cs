using System;
using Engine.Audio;

namespace UnityEngine;

/// <summary>
/// Звук как в Unity. Сгенерированный: AudioClip.Create(name, samples, channels, frequency, false) + SetData(отсчёты, 0).
/// Из файла: Resources.Load&lt;AudioClip&gt;("Sounds/jump") (WAV).
/// </summary>
public sealed class AudioClip : Object
{
    public delegate void PCMReaderCallback(float[] data);

    public delegate void PCMSetPositionCallback(int position);

    private readonly float[] _data;
    private SoundEffect _sound;
    private int _version;
    private int _builtVersion = -1;

    private AudioClip(string name, int lengthSamples, int channels, int frequency)
    {
        this.name = name ?? "";
        samples = lengthSamples;
        this.channels = channels;
        this.frequency = frequency;
        _data = new float[lengthSamples * channels];
    }

    /// <summary>Обёртка над звуком движка (данные не читаются: GetData не работает).</summary>
    public AudioClip(SoundEffect sound, string name = null)
    {
        _sound = sound ?? throw new ArgumentNullException(nameof(sound));
        _data = Array.Empty<float>();
        this.name = name ?? sound.Name;
        channels = sound.Channels;
        frequency = sound.SampleRate;
        samples = (int)MathF.Round(sound.Duration * sound.SampleRate);
        _builtVersion = _version;
    }

    /// <summary>Длина в секундах.</summary>
    public float length => frequency > 0 ? samples / (float)frequency : 0f;

    /// <summary>Отсчётов на канал.</summary>
    public int samples { get; }

    public int channels { get; }

    public int frequency { get; }

    public bool preloadAudioData => true;

    public bool ambisonic => false;

    public AudioDataLoadState loadState => AudioDataLoadState.Loaded;

    /// <summary>
    /// Пустой звук нужной длины. lengthSamples — отсчётов на канал, channels — 1 (моно) или 2 (стерео),
    /// frequency — частота (например, 44100). stream здесь не важен: звук всегда целиком в памяти.
    /// </summary>
    public static AudioClip Create(string name, int lengthSamples, int channels, int frequency, bool stream)
    {
        if (lengthSamples <= 0)
            throw new ArgumentException("Length of created clip must be larger than 0");
        if (channels is not (1 or 2))
            throw new ArgumentException("Поддерживается 1 или 2 канала.");
        if (frequency <= 0)
            throw new ArgumentException("Frequency in created clip must be greater than 0");
        return new AudioClip(name, lengthSamples, channels, frequency);
    }

    /// <summary>Звук, заполняемый функцией (вызывается один раз для всего звука).</summary>
    public static AudioClip Create(string name, int lengthSamples, int channels, int frequency, bool stream,
        PCMReaderCallback pcmreadercallback)
    {
        var clip = Create(name, lengthSamples, channels, frequency, stream);
        if (pcmreadercallback is not null)
        {
            pcmreadercallback(clip._data);
            clip._version++;
        }
        return clip;
    }

    public static AudioClip Create(string name, int lengthSamples, int channels, int frequency, bool stream,
        PCMReaderCallback pcmreadercallback, PCMSetPositionCallback pcmsetpositioncallback)
    {
        pcmsetpositioncallback?.Invoke(0);
        return Create(name, lengthSamples, channels, frequency, stream, pcmreadercallback);
    }

    /// <summary>Записать отсчёты (-1..1; у стерео чередуются левый/правый) начиная с отсчёта offsetSamples.</summary>
    public bool SetData(float[] data, int offsetSamples)
    {
        if (data is null)
            throw new ArgumentNullException(nameof(data));
        if (_data.Length == 0)
        {
            Debug.LogError($"AudioClip.SetData: у звука «{name}» нет своих данных (он загружен из файла).");
            return false;
        }
        int start = offsetSamples * channels;
        if (start < 0 || start >= _data.Length)
            return false;
        int count = Math.Min(data.Length, _data.Length - start);
        Array.Copy(data, 0, _data, start, count);
        _version++;
        return true;
    }

    /// <summary>Прочитать отсчёты.</summary>
    public bool GetData(float[] data, int offsetSamples)
    {
        if (data is null)
            throw new ArgumentNullException(nameof(data));
        if (_data.Length == 0)
            return false;
        int start = offsetSamples * channels;
        if (start < 0 || start >= _data.Length)
            return false;
        Array.Copy(_data, start, data, 0, Math.Min(data.Length, _data.Length - start));
        return true;
    }

    public bool LoadAudioData() => true;

    public bool UnloadAudioData() => true;

    /// <summary>Звук движка для этих данных (собирается заново после SetData).</summary>
    internal SoundEffect GetSound(AudioSystem audio)
    {
        if (_builtVersion == _version && _sound is not null)
            return _sound;
        if (_data.Length == 0)
            return _sound;
        var game = UnityRuntime.Game;
        int version = _version;
        // Через Content — чтобы буфер освободился вместе с остальными ресурсами игры.
        string key = $"unity-clip|{GetInstanceID()}|{version}";
        _sound = game is not null
            ? game.Content.GetOrCreate(key, () => SoundEffect.FromSamples(audio, _data, frequency, channels, name))
            : SoundEffect.FromSamples(audio, _data, frequency, channels, name);
        _builtVersion = version;
        return _sound;
    }

    internal override void ReleaseAsset() => _sound = null;
}

public enum AudioDataLoadState
{
    Unloaded = 0,
    Loading = 1,
    Loaded = 2,
    Failed = 3,
}
