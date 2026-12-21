using Brutal.Numerics;
using Brutal.OpenAlApi;

namespace Engine.Audio;

/// <summary>
/// Звук игры (OpenAL Soft): Game.Audio.
///   var hit = Content.LoadSound("Sounds/hit.wav");
///   Audio.Play(hit);                          // короткий звук, «выстрелил и забыл»
///   Audio.Play(hit, volume: 0.5f, pitch: 1.2f, pan: -0.5f);
///   Audio.PlayMusic(Content.LoadSound("Sounds/music.wav"));   // музыка по кругу, с плавным входом
/// Громкости: MasterVolume (всё), MusicVolume (музыка), SfxVolume (звуки) — от 0 до 1.
/// Если звуковой карты нет, игра работает дальше без звука (IsAvailable = false).
/// </summary>
public sealed class AudioSystem : IDisposable
{
    /// <summary>Сколько коротких звуков может звучать одновременно. Новый звук сверх этого заменит самый старый.</summary>
    public const int VoiceCount = 32;

    private readonly AlSource[] _voices = new AlSource[VoiceCount];
    private readonly SoundEffect?[] _voiceSounds = new SoundEffect?[VoiceCount];
    private readonly float[] _voiceVolumes = new float[VoiceCount];
    private readonly long[] _voiceStarted = new long[VoiceCount];
    private readonly List<SoundInstance> _instances = new();
    private Device? _device;
    private Context? _context;
    private long _playCounter;

    private AlSource _musicSource;
    private SoundEffect? _music;
    private float _musicTrackVolume = 1f;
    private float _musicFade;
    private float _musicFadeTarget;
    private float _musicFadeSpeed;
    private (SoundEffect Sound, float Volume, bool Loop, float Fade)? _nextMusic;

    private float _masterVolume = 1f;
    private float _musicVolume = 1f;
    private float _sfxVolume = 1f;
    private bool _muted;
    private bool _disposed;

    /// <summary>Звук работает (устройство открыто).</summary>
    public bool IsAvailable { get; private set; }

    /// <summary>Общая громкость 0..1.</summary>
    public float MasterVolume
    {
        get => _masterVolume;
        set
        {
            _masterVolume = Math.Clamp(value, 0f, 1f);
            ApplyMaster();
        }
    }

    /// <summary>Громкость музыки 0..1.</summary>
    public float MusicVolume
    {
        get => _musicVolume;
        set
        {
            _musicVolume = Math.Clamp(value, 0f, 1f);
            ApplyMusicGain();
        }
    }

    /// <summary>Громкость звуков (всё, кроме музыки) 0..1.</summary>
    public float SfxVolume
    {
        get => _sfxVolume;
        set
        {
            _sfxVolume = Math.Clamp(value, 0f, 1f);
            ApplySfxGains();
        }
    }

    /// <summary>Выключить весь звук (громкости сохраняются).</summary>
    public bool Muted
    {
        get => _muted;
        set
        {
            _muted = value;
            ApplyMaster();
        }
    }

    /// <summary>Сейчас играет музыка.</summary>
    public SoundEffect? CurrentMusic => _music;

    /// <summary>Сколько коротких звуков звучит прямо сейчас.</summary>
    public int ActiveVoices
    {
        get
        {
            if (!IsAvailable)
                return 0;
            int count = 0;
            for (int i = 0; i < VoiceCount; i++)
            {
                if (_voiceSounds[i] is not null && _voices[i].State == AlSourceState.Playing)
                    count++;
            }
            return count;
        }
    }

    internal void Initialize()
    {
        if (IsAvailable || _disposed)
            return;
        try
        {
            _device = OpenDefaultDevice();
            if (_device is null)
            {
                Console.WriteLine("[Audio] Звуковое устройство не найдено — игра будет без звука.");
                return;
            }
            _context = _device.CreateContext(new Context.CreateInfo());
            _context.MakeCurrent();

            // Без затухания по расстоянию: звуки «в голове», панорама — через направление.
            Al.DistanceModel = AlDistanceModel.None;

            for (int i = 0; i < VoiceCount; i++)
            {
                _voices[i] = Al.GenSource();
                if (_voices[i].IsNull())
                    throw new InvalidOperationException("OpenAL не смог создать источник звука.");
            }
            _musicSource = Al.GenSource();
            if (_musicSource.IsNull())
                throw new InvalidOperationException("OpenAL не смог создать музыкальный источник.");
            _musicSource.SourceRelative = true;
            _musicSource.Position = new float3(0f, 0f, 0f);

            IsAvailable = true;
            ApplyMaster();
        }
        catch (Exception exception)
        {
            Console.WriteLine($"[Audio] Не удалось запустить звук: {exception.Message}. Игра будет без звука.");
            ReleaseNativeResources();
        }
    }

    private static Device? OpenDefaultDevice()
    {
        // null — устройство по умолчанию. Если так не вышло — по имени устройства по умолчанию.
        try
        {
            var device = Alc.OpenDevice(null!);
            if (device is not null && !device.IsNull())
                return device;
        }
        catch (Exception)
        {
        }

        string? name = Alc.GetDefaultDeviceSpecifier();
        if (string.IsNullOrEmpty(name))
            return null;
        var named = Alc.OpenDevice(name);
        return named is not null && !named.IsNull() ? named : null;
    }

    /// <summary>Загрузить звук из WAV-файла (лучше через Content.LoadSound — с кэшем).</summary>
    public SoundEffect LoadSound(string path) => SoundEffect.Load(this, path);

    /// <summary>
    /// Короткий звук: выстрел, шаг, монетка. Можно запускать много раз подряд — звуки наложатся.
    /// volume 0..1, pitch — скорость и высота (1 — как есть, 2 — выше на октаву),
    /// pan — панорама от -1 (лево) до 1 (право), только для моно-звуков.
    /// </summary>
    public void Play(SoundEffect? sound, float volume = 1f, float pitch = 1f, float pan = 0f)
    {
        if (!IsAvailable || sound is null || sound.Buffer.IsNull() || volume <= 0f)
            return;

        int voice = FindVoice();
        var source = _voices[voice];
        try
        {
            source.Stop();
            source.Buffer = sound.Buffer;
            source.Looping = false;
            source.Pitch = Math.Clamp(pitch, 0.1f, 4f);
            SetPan(source, pan);
            _voiceSounds[voice] = sound;
            _voiceVolumes[voice] = volume;
            _voiceStarted[voice] = ++_playCounter;
            source.Gain = SfxGain(volume);
            source.Play();
        }
        catch (Exception exception)
        {
            Console.WriteLine($"[Audio] Ошибка воспроизведения «{sound.Name}»: {exception.Message}");
        }
    }

    /// <summary>
    /// Звук, которым управляешь сам: зациклить (мотор, дождь), менять громкость и высоту на лету, остановить.
    /// Не забудь Dispose(), когда он больше не нужен.
    /// </summary>
    public SoundInstance CreateInstance(SoundEffect sound)
    {
        AlSource source = default;
        if (IsAvailable && !sound.Buffer.IsNull())
        {
            source = Al.GenSource();
            source.Buffer = sound.Buffer;
        }
        var instance = new SoundInstance(this, sound, source);
        _instances.Add(instance);
        return instance;
    }

    /// <summary>
    /// Включить музыку. Если играет другая — она плавно затихнет за fade секунд, а новая плавно войдёт.
    /// Та же музыка уже играет — только меняется громкость.
    /// </summary>
    public void PlayMusic(SoundEffect? music, float volume = 1f, bool loop = true, float fade = 0.75f)
    {
        if (!IsAvailable || music is null || music.Buffer.IsNull())
            return;

        if (ReferenceEquals(music, _music) && _musicFadeTarget > 0f)
        {
            _musicTrackVolume = volume;
            _nextMusic = null;
            _musicSource.Looping = loop;
            ApplyMusicGain();
            return;
        }

        if (_music is not null && _musicFade > 0f && fade > 0f)
        {
            // Сначала затихает текущая, потом войдёт новая.
            _nextMusic = (music, volume, loop, fade);
            FadeMusicTo(0f, fade);
            return;
        }

        StartMusic(music, volume, loop, fade);
    }

    /// <summary>Остановить музыку (плавно за fade секунд, 0 — сразу).</summary>
    public void StopMusic(float fade = 0.75f)
    {
        _nextMusic = null;
        if (!IsAvailable || _music is null)
            return;
        if (fade <= 0f)
        {
            _musicSource.Stop();
            _music = null;
            _musicFade = 0f;
            _musicFadeTarget = 0f;
            return;
        }
        FadeMusicTo(0f, fade);
    }

    /// <summary>Пауза музыки (например, в меню паузы).</summary>
    public void PauseMusic()
    {
        if (IsAvailable && _music is not null && _musicSource.State == AlSourceState.Playing)
            _musicSource.Pause();
    }

    /// <summary>Продолжить музыку после PauseMusic.</summary>
    public void ResumeMusic()
    {
        if (IsAvailable && _music is not null && _musicSource.State == AlSourceState.Paused)
            _musicSource.Play();
    }

    /// <summary>Остановить все короткие звуки (музыка и SoundInstance продолжают).</summary>
    public void StopAllSounds()
    {
        if (!IsAvailable)
            return;
        for (int i = 0; i < VoiceCount; i++)
        {
            _voices[i].Stop();
            _voiceSounds[i] = null;
        }
    }

    internal void Update(float dt)
    {
        if (!IsAvailable)
            return;

        if (_musicFade != _musicFadeTarget)
        {
            float step = _musicFadeSpeed * dt;
            _musicFade = _musicFade < _musicFadeTarget
                ? MathF.Min(_musicFadeTarget, _musicFade + step)
                : MathF.Max(_musicFadeTarget, _musicFade - step);
            ApplyMusicGain();

            if (_musicFade <= 0f && _musicFadeTarget <= 0f)
            {
                _musicSource.Stop();
                _music = null;
                if (_nextMusic is { } next)
                {
                    _nextMusic = null;
                    StartMusic(next.Sound, next.Volume, next.Loop, next.Fade);
                }
            }
        }

        // Музыка без повтора доиграла.
        if (_music is not null && _musicFadeTarget > 0f && _musicSource.State == AlSourceState.Stopped)
        {
            _music = null;
            _musicFade = 0f;
            _musicFadeTarget = 0f;
        }
    }

    /// <summary>Звук выгружают: отцепить его от всех источников, иначе OpenAL не даст удалить буфер.</summary>
    internal void Release(SoundEffect sound)
    {
        if (!IsAvailable)
            return;
        for (int i = 0; i < VoiceCount; i++)
        {
            if (ReferenceEquals(_voiceSounds[i], sound))
            {
                _voices[i].Stop();
                _voices[i].Buffer = AlBuffer.Null;
                _voiceSounds[i] = null;
            }
        }
        if (ReferenceEquals(_music, sound) || ReferenceEquals(_nextMusic?.Sound, sound))
        {
            _musicSource.Stop();
            _musicSource.Buffer = AlBuffer.Null;
            _music = null;
            _nextMusic = null;
            _musicFade = _musicFadeTarget = 0f;
        }
        for (int i = _instances.Count - 1; i >= 0; i--)
        {
            if (ReferenceEquals(_instances[i].Sound, sound))
                _instances[i].Dispose();
        }
    }

    internal void RemoveInstance(SoundInstance instance) => _instances.Remove(instance);

    internal float SfxGain(float volume) => _sfxVolume * volume;

    internal static void SetPan(AlSource source, float pan)
    {
        // Источник на единичной окружности перед слушателем: -1 — слева, 1 — справа.
        pan = Math.Clamp(pan, -1f, 1f);
        source.SourceRelative = true;
        source.Position = new float3(pan, 0f, -MathF.Sqrt(1f - pan * pan));
    }

    private void StartMusic(SoundEffect music, float volume, bool loop, float fade)
    {
        _musicSource.Stop();
        _musicSource.Buffer = music.Buffer;
        _musicSource.Looping = loop;
        _music = music;
        _musicTrackVolume = volume;
        _musicFade = fade > 0f ? 0f : 1f;
        _musicFadeTarget = 1f;
        _musicFadeSpeed = fade > 0f ? 1f / fade : 0f;
        ApplyMusicGain();
        _musicSource.Play();
    }

    private void FadeMusicTo(float target, float seconds)
    {
        _musicFadeTarget = target;
        _musicFadeSpeed = seconds > 0f ? 1f / seconds : float.MaxValue;
    }

    private int FindVoice()
    {
        int oldest = 0;
        for (int i = 0; i < VoiceCount; i++)
        {
            if (_voiceSounds[i] is null)
                return i;
            var state = _voices[i].State;
            if (state != AlSourceState.Playing && state != AlSourceState.Paused)
                return i;
            if (_voiceStarted[i] < _voiceStarted[oldest])
                oldest = i;
        }
        return oldest; // все заняты — заменяем самый старый звук
    }

    private void ApplyMaster()
    {
        if (IsAvailable)
            Al.Listener.Gain = _muted ? 0f : _masterVolume;
    }

    private void ApplyMusicGain()
    {
        if (IsAvailable)
            _musicSource.Gain = _musicVolume * _musicTrackVolume * _musicFade;
    }

    private void ApplySfxGains()
    {
        if (!IsAvailable)
            return;
        for (int i = 0; i < VoiceCount; i++)
        {
            if (_voiceSounds[i] is not null)
                _voices[i].Gain = SfxGain(_voiceVolumes[i]);
        }
        foreach (var instance in _instances)
            instance.ApplyGain();
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        ReleaseNativeResources();
    }

    // Работает и после частично выполненного Initialize: каждый handle освобождаем независимо.
    private void ReleaseNativeResources()
    {
        foreach (var instance in _instances.ToArray())
            Release(instance.Dispose);
        _instances.Clear();
        for (int i = 0; i < VoiceCount; i++)
        {
            var voice = _voices[i];
            _voices[i] = default;
            _voiceSounds[i] = null;
            if (voice.IsNull()) continue;
            Release(voice.Stop);
            Release(voice.Delete);
        }
        if (!_musicSource.IsNull())
        {
            var music = _musicSource;
            _musicSource = default;
            Release(music.Stop);
            Release(music.Delete);
        }
        _music = null;
        _nextMusic = null;
        IsAvailable = false;
        Release(() => _context?.Dispose());
        _context = null;
        Release(() => _device?.Dispose());
        _device = null;
    }

    private static void Release(Action action)
    {
        try { action(); }
        catch (Exception exception) { Console.WriteLine($"[Audio] Ошибка при закрытии звука: {exception.Message}"); }
    }
}
