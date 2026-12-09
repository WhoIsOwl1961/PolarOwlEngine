using System.Numerics;
using Engine;
using Engine.Graphics;
using Engine.UI;

namespace Sandbox;

/// <summary>
/// Меню паузы (Esc) в Game.UI — поверх любой сцены. Пока меню открыто, сцена стоит (Game.Paused).
/// Показывает все элементы интерфейса: кнопки, переключатели, ползунки, поле ввода.
/// Настройки сохраняются в Prefs и восстанавливаются при следующем запуске.
/// </summary>
public sealed class PauseMenu
{
    private readonly SandboxGame _game;
    private readonly Panel _overlay;
    private readonly Toggle _fullscreen;
    private readonly Toggle _vsync;
    private readonly Toggle _stats;
    private readonly Slider _master;
    private readonly Slider _music;
    private readonly Slider _sfx;
    private readonly TextBox _name;

    public PauseMenu(SandboxGame game)
    {
        _game = game;

        // Затемнение на весь экран: перехватывает мышь, чтобы клики не уходили в игру.
        _overlay = game.UI.Add(new Panel
        {
            Name = "PauseMenu",
            Stretch = true,
            Background = new Color(0f, 0f, 0f, 0.55f),
            CornerRadius = 0f,
            Visible = false,
        });

        var window = _overlay.Add(new StackPanel
        {
            Anchor = new Vector2(0.5f, 0.5f),
            Pivot = new Vector2(0.5f, 0.5f),
            Size = new Vector2(440f, 0f), // ширина задана, высота — по содержимому
            ShowBackground = true,
            Padding = 24f,
            Spacing = 10f,
        });

        window.Add(new Label("Пауза") { Font = game.Content.DefaultFontLarge, Align = TextAlign.Center });
        window.Add(new Button("Продолжить", Close));
        window.Add(new Button("Следующая сцена", () =>
        {
            Close();
            _game.NextScene();
        }));

        _fullscreen = window.Add(new Toggle("Полный экран (F11)", onChanged: game.SetFullscreen));
        _vsync = window.Add(new Toggle("Вертикальная синхронизация (V)", onChanged: game.SetVSync));
        _stats = window.Add(new Toggle("Статистика (F3)", onChanged: game.SetShowStats));

        _master = AddVolume(window, "Общая громкость", "master");
        _music = AddVolume(window, "Музыка", "music");
        _sfx = AddVolume(window, "Звуки", "sfx");

        window.Add(new Label("Имя игрока (Enter — сохранить)") { Color = UITheme.Default.TextMuted });
        _name = window.Add(new TextBox { Placeholder = "Как тебя зовут?", MaxLength = 20 });
        _name.Submitted += text => _game.SetPlayerName(text);

        window.Add(new Button("Выйти из игры", game.Quit) { Background = Color.FromHex(0x8A2F3A) });
    }

    public bool IsOpen => _overlay.Visible;

    public void Toggle()
    {
        if (IsOpen)
            Close();
        else
            Open();
    }

    public void Open()
    {
        // Состояние могло поменяться клавишами (F11, V, F3) — показываем актуальное.
        _fullscreen.SetIsOnWithoutNotify(_game.Window.IsFullscreen);
        _vsync.SetIsOnWithoutNotify(_game.Window.VSync);
        _stats.SetIsOnWithoutNotify(_game.ShowStats);
        _master.Value = _game.Audio.MasterVolume * 100f;
        _music.Value = _game.Audio.MusicVolume * 100f;
        _sfx.Value = _game.Audio.SfxVolume * 100f;
        _name.Text = _game.PlayerName;

        _overlay.Visible = true;
        _game.Paused = true;
        _game.Audio.Play(SandboxAssets.Click, 0.6f);
    }

    public void Close()
    {
        // Имя применяется и без Enter — при закрытии меню.
        _game.SetPlayerName(_name.Text);
        _game.UI.Focus(null);
        _overlay.Visible = false;
        _game.Paused = false;
    }

    private Slider AddVolume(StackPanel window, string title, string channel)
    {
        // Строка «подпись — ползунок»: горизонтальная панель, дети по центру по вертикали.
        var row = window.Add(new StackPanel { Orientation = Orientation.Horizontal, ChildAlignment = UIAlign.Center, Spacing = 12f });
        var label = row.Add(new Label { Size = new Vector2(170f, 0f) });
        var slider = row.Add(new Slider { Min = 0f, Max = 100f, Step = 1f, Size = new Vector2(210f, 28f) });

        void Show(float value) => label.Text = $"{title}: {value:0}%";
        slider.ValueChanged += value =>
        {
            Show(value);
            _game.SetVolume(channel, value / 100f);
        };
        Show(slider.Value);
        return slider;
    }
}
