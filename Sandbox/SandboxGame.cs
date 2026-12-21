using System.Numerics;
using Engine;
using Engine.Graphics;
using Engine.Input;
using Engine.Serialization;
using Engine.UI;

namespace Sandbox;

/// <summary>
/// Песочница движка. Сама игра почти пустая: грузит общие ресурсы, переключает сцены,
/// держит меню паузы (Esc), музыку и настройки игрока, рисует статистику поверх любой сцены.
/// Вся логика — в сценах (папка Scenes) и компонентах (папка Components).
/// </summary>
public sealed class SandboxGame : Game
{
    private float _statsTimer;
    private string _statsText = "";
    private PauseMenu _menu = null!;

    public SandboxGame(GameConfig config) : base(config)
    {
    }

    /// <summary>Показывать панель статистики (F3).</summary>
    public bool ShowStats { get; set; } = true;

    /// <summary>Имя игрока из меню паузы (сохраняется в настройках).</summary>
    public string PlayerName { get; set; } = "Игрок";

    protected override void Load()
    {
        LetterboxColor = new Color(0.02f, 0.02f, 0.03f);
        SandboxAssets.Load(Content);

        // Звук нажатия для всех кнопок и переключателей интерфейса.
        UITheme.Default.ClickSound = SandboxAssets.Click;

        LoadSettings();
        _menu = new PauseMenu(this);
        Audio.PlayMusic(SandboxAssets.Music, volume: 0.6f, fade: 2f);
        LoadScene(new PlaygroundScene());

        Console.WriteLine("Общие клавиши: Esc — меню паузы, Tab — следующая сцена, F3 — статистика, F11 или Alt+Enter — полный экран, V — VSync, M — звук вкл/выкл.");
        if (Editor is not null)
            Console.WriteLine("F1 — редактор сцен (Dear ImGui).");
        Console.WriteLine($"Сохранения и настройки: {Saves.FolderPath}");
        if (!Audio.IsAvailable)
            Console.WriteLine("[!] Звук недоступен: игра работает без него.");
#if DEBUG
        Console.WriteLine("[!] Сборка Debug: код не оптимизирован, замеры скорости занижены. Для честного замера: Release + Ctrl+F5.");
#endif
        if (System.Diagnostics.Debugger.IsAttached)
            Console.WriteLine("[!] Запущено под отладчиком (F5): это тоже замедляет игру. Для замера скорости запускай через Ctrl+F5.");
    }

    /// <summary>Сцена из файла: собрана в редакторе (F1) и сохранена в JSON.</summary>
    public const string DemoScenePath = "Scenes/demo.scene";

    /// <summary>Следующая сцена по кругу: Площадка → Мячики → Деревня → Физика → Unity → Сцена из файла.</summary>
    public void NextScene()
    {
        LoadScene(Scene switch
        {
            PlaygroundScene => new BallsScene(),
            BallsScene => new VillageScene(),
            VillageScene => new PhysicsScene(),
            PhysicsScene => new UnityDemoScene(),
            UnityDemoScene => new FileScene(DemoScenePath),
            _ => new PlaygroundScene(),
        });
    }

    public void SetFullscreen(bool fullscreen)
    {
        Window.SetFullscreen(fullscreen);
        Prefs.SetBool("fullscreen", fullscreen);
    }

    public void SetVSync(bool vsync)
    {
        Window.VSync = vsync;
        Prefs.SetBool("vsync", vsync);
    }

    public void SetShowStats(bool show)
    {
        ShowStats = show;
        Prefs.SetBool("stats", show);
    }

    public void SetPlayerName(string name)
    {
        PlayerName = string.IsNullOrWhiteSpace(name) ? "Игрок" : name.Trim();
        Prefs.SetString("playerName", PlayerName);
    }

    /// <summary>Громкость по имени настройки: master, music, sfx (0..1).</summary>
    public void SetVolume(string channel, float value)
    {
        switch (channel)
        {
            case "master":
                Audio.MasterVolume = value;
                break;
            case "music":
                Audio.MusicVolume = value;
                break;
            default:
                Audio.SfxVolume = value;
                break;
        }
        Prefs.SetFloat("volume." + channel, value);
    }

    private void LoadSettings()
    {
        // Настройки из прошлого запуска (%AppData%\...\preferences.cfg). Нет файла — значения по умолчанию.
        Audio.MasterVolume = Prefs.GetFloat("volume.master", 0.8f);
        Audio.MusicVolume = Prefs.GetFloat("volume.music", 0.7f);
        Audio.SfxVolume = Prefs.GetFloat("volume.sfx", 0.9f);
        ShowStats = Prefs.GetBool("stats", true);
        PlayerName = Prefs.GetString("playerName", "Игрок");
        if (Prefs.HasKey("vsync"))
            Window.VSync = Prefs.GetBool("vsync");
        if (Prefs.GetBool("fullscreen"))
            Window.SetFullscreen(true);
    }

    protected override void Update(float dt)
    {
        if (Keyboard.WasPressed(Key.Escape))
            _menu.Toggle();

        bool altEnter = Keyboard.WasPressed(Key.Enter) && (Keyboard.IsDown(Key.LeftAlt) || Keyboard.IsDown(Key.RightAlt));
        if (Keyboard.WasPressed(Key.F11) || altEnter)
            SetFullscreen(!Window.IsFullscreen);

        if (Keyboard.WasPressed(Key.V))
        {
            SetVSync(!Window.VSync);
            Console.WriteLine($"VSync {(Window.VSync ? "включён" : "выключен")}");
        }

        if (Keyboard.WasPressed(Key.M))
            Audio.Muted = !Audio.Muted;

        if (Keyboard.WasPressed(Key.F3))
            SetShowStats(!ShowStats);

        if (Keyboard.WasPressed(Key.Tab) && !Paused)
            NextScene();

        _statsTimer += dt;
        if (_statsTimer >= 1f)
        {
            _statsTimer = 0f;
            UpdateStatsText();
        }
    }

    private void UpdateStatsText()
    {
        _statsText =
            $"FPS {Time.Fps:0}{(Window.VSync ? " (VSync)" : MaxFps > 0 ? $" (лимит {MaxFps})" : "")}\n" +
            $"логика {Time.UpdateMs:0.0} мс · отрисовка {Time.RenderMs:0.0} мс\n" +
            $"объектов {Scene?.ObjectCount ?? 0} · спрайтов {Sprites.SpritesDrawn} · вызовов {Sprites.DrawCalls}";
        if (Scene is { HasPhysics: true } scene)
        {
            var physics = scene.Physics;
            _statsText += $"\nфизика: тел {physics.BodyCount} (не спят {physics.AwakeBodyCount}) · шаг {physics.StepMs:0.00} мс";
        }
        if (Audio.IsAvailable)
            _statsText += $"\nзвуков {Audio.ActiveVoices}{(Audio.Muted ? " · звук выключен (M)" : "")}";
        Console.WriteLine(_statsText.Replace('\n', ' ').Replace(" · ", " | "));
    }

    // Рисуется поверх любой сцены (но под меню паузы).
    protected override void Draw()
    {
        if (!ShowStats || _statsText.Length == 0)
            return;

        var font = Content.DefaultFont;
        Vector2 size = font.MeasureString(_statsText);
        var position = new Vector2(ScreenWidth - size.X - 16f, 12f);

        Sprites.Begin();
        Sprites.DrawRect(position - new Vector2(8f, 6f), size + new Vector2(16f, 12f), Color.Black.WithAlpha(0.5f));
        Sprites.DrawString(font, _statsText, position, Color.White, align: TextAlign.Right);
        Sprites.End();
    }
}
