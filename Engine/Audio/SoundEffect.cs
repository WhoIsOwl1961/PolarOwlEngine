using System.Buffers.Binary;
using System.Text;
using Brutal.OpenAlApi;

namespace Engine.Audio;

/// <summary>
/// Звук в памяти (буфер OpenAL). Загружается из WAV: Content.LoadSound("Sounds/jump.wav").
/// Поддерживается WAV PCM 8/16/24/32 бит и float 32 бит, моно и стерео (OGG и MP3 — пока нет).
/// Для коротких звуков лучше моно: у них работает панорама (pan).
/// </summary>
public sealed class SoundEffect : IDisposable
{
    private readonly AudioSystem _audio;
    private bool _disposed;

    private SoundEffect(AudioSystem audio, string name, AlBuffer buffer, int sampleRate, int channels, float duration)
    {
        _audio = audio;
        Name = name;
        Buffer = buffer;
        SampleRate = sampleRate;
        Channels = channels;
        Duration = duration;
    }

    /// <summary>
    /// Откуда ресурс: ключ в Content (например, "texture|player.png|True").
    /// По нему сцены и префабы в JSON ссылаются на ресурс. null — создан кодом не через Content.
    /// </summary>
    public string? AssetKey { get; internal set; }

    public string Name { get; }

    /// <summary>Длительность в секундах.</summary>
    public float Duration { get; }

    public int SampleRate { get; }

    /// <summary>1 — моно, 2 — стерео.</summary>
    public int Channels { get; }

    internal AlBuffer Buffer { get; private set; }

    /// <summary>Загрузить WAV-файл. Если звука нет (нет устройства), вернётся «тихий» звук — игра не упадёт.</summary>
    public static SoundEffect Load(AudioSystem audio, string path)
    {
        if (!File.Exists(path))
            throw new FileNotFoundException($"Звук не найден: {path}", path);
        return FromWav(audio, File.ReadAllBytes(path), Path.GetFileName(path));
    }

    /// <summary>Звук из байтов WAV-файла (например, из ресурса внутри .dll).</summary>
    public static SoundEffect FromWav(AudioSystem audio, ReadOnlySpan<byte> wav, string name = "sound")
    {
        var info = ParseWav(wav, name);
        var data = wav.Slice(info.DataOffset, info.DataLength);
        if (info.SourceBits is 24 or 32)
        {
            // Целые 24 и 32 бит OpenAL не понимает — переводим в float 32.
            byte[] converted = ConvertToFloat(data, info.SourceBits);
            return Create(audio, name, info.Format, converted, info.SampleRate, info.Channels, info.BytesPerFrame);
        }
        return Create(audio, name, info.Format, data, info.SampleRate, info.Channels, info.BytesPerFrame);
    }

    /// <summary>
    /// Звук из отсчётов -1..1 (сгенерированный кодом: писк, шум, тон).
    /// Для стерео отсчёты чередуются: левый, правый, левый, правый...
    /// </summary>
    public static SoundEffect FromSamples(AudioSystem audio, ReadOnlySpan<float> samples, int sampleRate, int channels = 1, string name = "generated")
    {
        if (channels is not (1 or 2))
            throw new ArgumentOutOfRangeException(nameof(channels), "Поддерживается 1 или 2 канала.");
        var pcm = new byte[samples.Length * 2];
        for (int i = 0; i < samples.Length; i++)
        {
            short value = (short)(Math.Clamp(samples[i], -1f, 1f) * short.MaxValue);
            BinaryPrimitives.WriteInt16LittleEndian(pcm.AsSpan(i * 2), value);
        }
        var format = channels == 1 ? AlFormat.Mono16 : AlFormat.Stereo16;
        return Create(audio, name, format, pcm, sampleRate, channels, channels * 2);
    }

    private static SoundEffect Create(AudioSystem audio, string name, AlFormat format, ReadOnlySpan<byte> data,
        int sampleRate, int channels, int bytesPerFrame)
    {
        int frames = data.Length / bytesPerFrame;
        data = data[..(frames * bytesPerFrame)]; // OpenAL хочет целое число кадров
        float duration = sampleRate > 0 ? frames / (float)sampleRate : 0f;

        AlBuffer buffer = default;
        if (audio.IsAvailable && frames > 0)
        {
            buffer = Al.GenBuffer();
            buffer.SetData(format, data, sampleRate);
        }
        return new SoundEffect(audio, name, buffer, sampleRate, channels, duration);
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        if (Buffer.IsNull())
            return;
        try
        {
            _audio.Release(this);
            if (_audio.IsAvailable)
                Buffer.Delete();
        }
        catch (Exception exception)
        {
            Console.WriteLine($"[Audio] Не удалось выгрузить «{Name}»: {exception.Message}");
        }
        Buffer = default;
    }

    public override string ToString() => $"{Name} ({Duration:0.00} с, {(Channels == 1 ? "моно" : "стерео")}, {SampleRate} Гц)";

    // ---------- WAV ----------

    private readonly record struct WavInfo(AlFormat Format, int SampleRate, int Channels, int BytesPerFrame,
        int DataOffset, int DataLength, int SourceBits = 0);

    private static byte[] ConvertToFloat(ReadOnlySpan<byte> data, int bits)
    {
        int bytesPerSample = bits / 8;
        int count = data.Length / bytesPerSample;
        var result = new byte[count * 4];
        for (int i = 0; i < count; i++)
        {
            var sample = data.Slice(i * bytesPerSample, bytesPerSample);
            float value = bits == 24
                ? ((sample[0] << 8 | sample[1] << 16 | sample[2] << 24) >> 8) / 8388608f
                : BinaryPrimitives.ReadInt32LittleEndian(sample) / 2147483648f;
            BinaryPrimitives.WriteSingleLittleEndian(result.AsSpan(i * 4), value);
        }
        return result;
    }

    private static WavInfo ParseWav(ReadOnlySpan<byte> wav, string name)
    {
        if (wav.Length < 12 || !wav[..4].SequenceEqual("RIFF"u8) || !wav.Slice(8, 4).SequenceEqual("WAVE"u8))
            throw new InvalidDataException($"«{name}» — не WAV-файл (нет заголовка RIFF/WAVE).");

        int formatTag = 0, channels = 0, sampleRate = 0, bits = 0;
        int dataOffset = -1, dataLength = 0;
        int position = 12;
        while (position + 8 <= wav.Length)
        {
            var id = wav.Slice(position, 4);
            int size = (int)Math.Min(BinaryPrimitives.ReadUInt32LittleEndian(wav.Slice(position + 4, 4)), int.MaxValue);
            int body = position + 8;
            if (id.SequenceEqual("fmt "u8) && body + 16 <= wav.Length)
            {
                formatTag = BinaryPrimitives.ReadUInt16LittleEndian(wav.Slice(body, 2));
                channels = BinaryPrimitives.ReadUInt16LittleEndian(wav.Slice(body + 2, 2));
                sampleRate = (int)BinaryPrimitives.ReadUInt32LittleEndian(wav.Slice(body + 4, 4));
                bits = BinaryPrimitives.ReadUInt16LittleEndian(wav.Slice(body + 14, 2));
                // WAVE_FORMAT_EXTENSIBLE: настоящий формат — в первых двух байтах SubFormat.
                if (formatTag == 0xFFFE && size >= 26 && body + 26 <= wav.Length)
                    formatTag = BinaryPrimitives.ReadUInt16LittleEndian(wav.Slice(body + 24, 2));
            }
            else if (id.SequenceEqual("data"u8))
            {
                dataOffset = body;
                dataLength = Math.Min(size, wav.Length - body); // бывает «бесконечный» размер у потоковых записей
                break;
            }
            position = body + size + (size & 1); // блоки выровнены по 2 байта
        }

        if (dataOffset < 0 || channels == 0 || sampleRate == 0)
            throw new InvalidDataException($"«{name}»: в WAV нет блока fmt или data.");
        if (channels is not (1 or 2))
            throw new NotSupportedException($"«{name}»: {channels} каналов. Поддерживается моно и стерео.");

        bool mono = channels == 1;
        switch (formatTag, bits)
        {
            case (1, 8):
                return new WavInfo(mono ? AlFormat.Mono8 : AlFormat.Stereo8, sampleRate, channels, channels, dataOffset, dataLength);
            case (1, 16):
                return new WavInfo(mono ? AlFormat.Mono16 : AlFormat.Stereo16, sampleRate, channels, channels * 2, dataOffset, dataLength);
            case (3, 32):
                return new WavInfo(mono ? AlFormat.MonoFloat32 : AlFormat.StereoFloat32, sampleRate, channels, channels * 4, dataOffset, dataLength);
            case (1, 24):
            case (1, 32):
                return new WavInfo(mono ? AlFormat.MonoFloat32 : AlFormat.StereoFloat32, sampleRate, channels, channels * 4,
                    dataOffset, dataLength, bits);
            default:
                throw new NotSupportedException(
                    $"«{name}»: сжатый WAV (формат {formatTag}). Нужен обычный PCM 16 бит.");
        }
    }
}

/// <summary>
/// Управляемый звук: зацикленный мотор, дождь, речь — можно менять громкость, высоту и панораму на лету.
/// Создаётся через Audio.CreateInstance(sound). Освободи через Dispose(), когда больше не нужен.
/// </summary>
public sealed class SoundInstance : IDisposable
{
    private readonly AudioSystem _audio;
    private AlSource _source;
    private float _volume = 1f;
    private float _pitch = 1f;
    private float _pan;
    private bool _loop;

    internal SoundInstance(AudioSystem audio, SoundEffect sound, AlSource source)
    {
        _audio = audio;
        Sound = sound;
        _source = source;
        if (!_source.IsNull())
        {
            AudioSystem.SetPan(_source, 0f);
            ApplyGain();
        }
    }

    public SoundEffect Sound { get; }

    public float Volume
    {
        get => _volume;
        set
        {
            _volume = Math.Clamp(value, 0f, 4f);
            ApplyGain();
        }
    }

    /// <summary>Высота и скорость: 1 — как есть.</summary>
    public float Pitch
    {
        get => _pitch;
        set
        {
            _pitch = Math.Clamp(value, 0.1f, 4f);
            if (!_source.IsNull())
                _source.Pitch = _pitch;
        }
    }

    /// <summary>Панорама -1 (лево) .. 1 (право). Только для моно-звуков.</summary>
    public float Pan
    {
        get => _pan;
        set
        {
            _pan = Math.Clamp(value, -1f, 1f);
            if (!_source.IsNull())
                AudioSystem.SetPan(_source, _pan);
        }
    }

    /// <summary>Повторять по кругу.</summary>
    public bool Loop
    {
        get => _loop;
        set
        {
            _loop = value;
            if (!_source.IsNull())
                _source.Looping = value;
        }
    }

    public bool IsPlaying => !_source.IsNull() && _source.State == AlSourceState.Playing;

    public bool IsPaused => !_source.IsNull() && _source.State == AlSourceState.Paused;

    /// <summary>Играть с начала (или продолжить после паузы).</summary>
    public void Play()
    {
        if (_source.IsNull())
            return;
        if (_source.State != AlSourceState.Paused)
            _source.Rewind();
        _source.Play();
    }

    public void Pause()
    {
        if (!_source.IsNull() && _source.State == AlSourceState.Playing)
            _source.Pause();
    }

    public void Stop()
    {
        if (!_source.IsNull())
            _source.Stop();
    }

    internal void ApplyGain()
    {
        if (!_source.IsNull())
            _source.Gain = _audio.SfxGain(_volume);
    }

    public void Dispose()
    {
        _audio.RemoveInstance(this);
        if (_source.IsNull())
            return;
        try
        {
            if (_audio.IsAvailable)
            {
                _source.Stop();
                _source.Buffer = AlBuffer.Null;
                _source.Delete();
            }
        }
        catch (Exception exception)
        {
            Console.WriteLine($"[Audio] Ошибка при удалении звука: {exception.Message}");
        }
        _source = default;
    }
}
