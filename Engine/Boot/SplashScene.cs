using System.Numerics;
using System.Reflection;
using Engine.Graphics;
using Engine.Input;
using Engine.Scenes;

namespace Engine.Boot;

/// <summary>
/// Заставки перед игрой:
/// 1) логотип BRUTAL — всегда, он обязателен по лицензии BRUTAL (пункт 2.2) до начала игры;
///    официальный логотип вшит в Engine.dll (Engine/Resources/BrutalLogo.png);
/// 2) фирменная заставка движка, только если GameConfig.ShowPolarOwlSplash;
/// 3) заставка студии (GameConfig.StudioName / StudioLogo), если GameConfig.ShowSplash.
/// Пропуск — любая клавиша или клик, но не раньше чем через секунду: логотип должен успеть прочитаться.
/// Потом загружается сцена, которую игра попросила в Load().
/// </summary>
internal sealed class SplashScene : Scene
{
    private const float FadeTime = 0.45f;
    private const float MinShowTime = 1.0f;

    private readonly Scene? _next;
    private readonly List<Page> _pages = new();
    private Color _previousClearColor;
    private int _index;
    private float _time;
    private bool _skipping;
    private Texture? _brutalLogo;
    private Texture? _studioLogo;
    private PolarOwlSplash? _polarOwl;

    public SplashScene(Scene? next)
    {
        _next = next;
    }

    private enum Page
    {
        Brutal,
        PolarOwl,
        Studio,
    }

    private static float Duration(Page page) => page switch
    {
        Page.Brutal => 2.6f,
        Page.PolarOwl => PolarOwlSplash.Duration,
        _ => 2.8f,
    };

    protected override void OnLoad()
    {
        _previousClearColor = Game.ClearColor;
        Game.ClearColor = Color.Black;

        LoadBrutalLogo();
        _pages.Add(Page.Brutal);

        var config = Game.Config;
        if (config.ShowPolarOwlSplash)
        {
            _polarOwl = new PolarOwlSplash(ScreenWidth, ScreenHeight);
            _pages.Add(Page.PolarOwl);
        }
        if (config.ShowSplash && !string.IsNullOrWhiteSpace(config.StudioLogo))
        {
            try
            {
                _studioLogo = Content.LoadTexture(config.StudioLogo);
            }
            catch (Exception exception)
            {
                Console.WriteLine($"[Splash] Логотип студии не загружен ({exception.Message}) — покажу название.");
            }
        }
        if (config.ShowSplash && (_studioLogo is not null || !string.IsNullOrWhiteSpace(config.StudioName)))
            _pages.Add(Page.Studio);
    }

    private void LoadBrutalLogo()
    {
        // Официальный логотип BRUTAL вшит в Engine.dll (Engine/Resources/BrutalLogo.png).
        using var logo = typeof(SplashScene).Assembly.GetManifestResourceStream("Engine.Resources.BrutalLogo.png");
        if (logo is not null)
            _brutalLogo = Texture.LoadFromMemory(ReadAll(logo));
        else
            Console.WriteLine("[Splash] В Engine.dll нет логотипа BRUTAL (Engine/Resources/BrutalLogo.png) — показана надпись.");
    }

    private static byte[] ReadAll(Stream stream)
    {
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return memory.ToArray();
    }

    protected override void OnUpdate(float dt)
    {
        if (_index >= _pages.Count)
            return;

        _time += dt;
        float duration = Duration(_pages[_index]);

        bool skip = Keyboard.WasPressed(Key.Space) || Keyboard.WasPressed(Key.Enter) || Keyboard.WasPressed(Key.Escape)
            || Mouse.WasPressed(MouseButton.Left) || Mouse.WasPressed(MouseButton.Right);
        if (skip && !_skipping && _time >= MinShowTime && _time < duration - FadeTime)
        {
            _skipping = true;
            _time = duration - FadeTime; // сразу к затуханию
        }

        if (_time >= duration)
        {
            _index++;
            _time = 0f;
            _skipping = false;
            if (_index >= _pages.Count)
                Finish();
        }
    }

    private void Finish()
    {
        Game.ClearColor = _previousClearColor;
        if (_next is not null)
            Game.LoadScene(_next);
    }

    protected override void OnUnload()
    {
        _brutalLogo?.Dispose();
        _polarOwl?.Dispose();
        // _studioLogo загружен через Content — освободится вместе с ним.
    }

    // Рисуем сами, без объектов: заставка — просто картинка на чёрном фоне.
    internal override void DrawCustom(SpriteBatch sprites)
    {
        if (_index >= _pages.Count)
            return;
        var page = _pages[_index];
        float duration = Duration(page);
        float alpha = Math.Clamp(MathF.Min(_time / FadeTime, (duration - _time) / FadeTime), 0f, 1f);

        sprites.Begin();
        if (page == Page.Brutal)
            DrawBrutal(sprites, alpha);
        else if (page == Page.PolarOwl)
            _polarOwl!.Draw(sprites, ScreenWidth, ScreenHeight, _time);
        else
            DrawStudio(sprites, alpha);
        sprites.End();
    }

    private void DrawBrutal(SpriteBatch sprites, float alpha)
    {
        var center = new Vector2(ScreenWidth / 2f, ScreenHeight / 2f);
        var font = Content.DefaultFont;
        var white = Color.White.WithAlpha(alpha);
        var gray = new Color(0.6f, 0.6f, 0.6f, alpha);

        float layoutScale = MathF.Min(ScreenWidth / 1280f, ScreenHeight / 720f);
        float logoBottom = center.Y;
        if (_brutalLogo is { } logo)
        {
            // Логотип без изменений, только масштаб (так требует лицензия).
            float maxWidth = ScreenWidth * 0.5f;
            float maxHeight = ScreenHeight * 0.35f;
            float scale = MathF.Min(maxWidth / logo.Width, maxHeight / logo.Height);
            var size = new Vector2(logo.Width, logo.Height) * scale;
            var topLeft = center - size / 2f - new Vector2(0f, 30f * layoutScale);
            sprites.Draw(logo, topLeft, null, white, 0f, Vector2.Zero, new Vector2(scale));
            logoBottom = topLeft.Y + size.Y;
        }

        float y = logoBottom + 28f * layoutScale;
        if (_brutalLogo is null)
        {
            DrawCentered(sprites, Content.DefaultFontLarge, "Made with BRUTAL", center.X, y, white, layoutScale);
            y += (Content.DefaultFontLarge.LineHeight + 6f) * layoutScale;
        }
        DrawCentered(sprites, font, "BRUTAL game development framework is Copyright (c) 2024 Ahwoo Limited.", center.X, y, gray, 0.8f * layoutScale);
    }

    private void DrawStudio(SpriteBatch sprites, float alpha)
    {
        var center = new Vector2(ScreenWidth / 2f, ScreenHeight / 2f);
        string name = Game.Config.StudioName ?? "";

        if (_studioLogo is { } logo)
        {
            float scale = MathF.Min(ScreenWidth * 0.5f / logo.Width, ScreenHeight * 0.45f / logo.Height);
            var size = new Vector2(logo.Width, logo.Height) * scale;
            sprites.Draw(logo, center - size / 2f - new Vector2(0f, 20f), null, Color.White.WithAlpha(alpha), 0f, Vector2.Zero, new Vector2(scale));
            if (name.Length > 0)
                DrawCentered(sprites, Content.DefaultFontLarge, name, center.X, center.Y + size.Y / 2f + 10f, Color.White.WithAlpha(alpha));
            return;
        }

        // Без картинки — сова, которая делает один шаг (One Owl Step).
        float hop = Math.Clamp((_time - 0.6f) / 0.45f, 0f, 1f);
        float eased = hop * hop * (3f - 2f * hop);
        float owlX = center.X - 40f + eased * 80f;
        float owlY = center.Y - 40f - MathF.Sin(hop * MathF.PI) * 26f;
        float blink = _time is > 1.7f and < 1.82f ? 0.15f : 1f;
        DrawOwl(sprites, new Vector2(owlX, owlY), 120f, alpha, blink);

        DrawCentered(sprites, Content.DefaultFontLarge, name, center.X, center.Y + 60f, new Color(0.95f, 0.92f, 0.85f, alpha));
    }

    private static void DrawCentered(SpriteBatch sprites, Font font, string text, float centerX, float y, Color color, float scale = 1f)
    {
        // DrawString рисует от левого края блока, поэтому центруем сами.
        float width = font.MeasureString(text, scale).X;
        sprites.DrawString(font, text, new Vector2(MathF.Round(centerX - width / 2f), MathF.Round(y)), color, scale);
    }

    /// <summary>Сова из кругов: тело, живот, уши, глаза с моргающими веками, клюв, лапки и тень.</summary>
    private void DrawOwl(SpriteBatch sprites, Vector2 center, float size, float alpha, float eyeOpen)
    {
        var circle = Content.CircleTexture;
        var pixel = sprites.Pixel;
        var body = new Color(0.45f, 0.32f, 0.22f, alpha);
        var belly = new Color(0.78f, 0.64f, 0.46f, alpha);
        var eyeWhite = new Color(0.98f, 0.95f, 0.86f, alpha);
        var pupil = new Color(0.12f, 0.09f, 0.07f, alpha);
        var beak = new Color(1f, 0.68f, 0.2f, alpha);

        void Ellipse(Vector2 c, float width, float height, Color color) =>
            sprites.Draw(circle, c, null, color, 0f, new Vector2(circle.Width / 2f, circle.Height / 2f),
                new Vector2(width / circle.Width, height / circle.Height));

        void Diamond(Vector2 c, float side, Color color) =>
            sprites.Draw(pixel, c, null, color, MathF.PI / 4f, new Vector2(0.5f), new Vector2(side));

        float s = size;
        Ellipse(center + new Vector2(0f, s * 0.62f), s * 0.8f, s * 0.12f, new Color(0f, 0f, 0f, 0.35f * alpha)); // тень
        Diamond(center + new Vector2(-s * 0.28f, -s * 0.42f), s * 0.2f, body);                                  // уши
        Diamond(center + new Vector2(s * 0.28f, -s * 0.42f), s * 0.2f, body);
        Ellipse(center, s * 0.9f, s * 1.1f, body);                                                               // тело
        Ellipse(center + new Vector2(0f, s * 0.2f), s * 0.55f, s * 0.6f, belly);                                 // живот
        for (int side = -1; side <= 1; side += 2)
        {
            var eye = center + new Vector2(side * s * 0.19f, -s * 0.18f);
            Ellipse(eye, s * 0.32f, s * 0.32f * eyeOpen, eyeWhite);
            Ellipse(eye + new Vector2(side * s * 0.02f, 0f), s * 0.13f, s * 0.13f * eyeOpen, pupil);
        }
        Diamond(center + new Vector2(0f, -s * 0.02f), s * 0.09f, beak);                                         // клюв
        Ellipse(center + new Vector2(-s * 0.14f, s * 0.54f), s * 0.16f, s * 0.07f, beak);                       // лапки
        Ellipse(center + new Vector2(s * 0.14f, s * 0.54f), s * 0.16f, s * 0.07f, beak);
    }
}
