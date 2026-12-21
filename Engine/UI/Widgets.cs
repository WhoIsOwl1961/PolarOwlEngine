using System.Numerics;
using Engine.Graphics;

namespace Engine.UI;

/// <summary>Надпись. Без заданного Size подстраивается под текст. Мышь не перехватывает.</summary>
public class Label : UIElement
{
    public Label()
    {
        BlocksMouse = false;
    }

    public Label(string text) : this()
    {
        Text = text;
    }

    public string Text { get; set; } = "";

    /// <summary>Свой шрифт (null — из темы). Крупный: Content.DefaultFontLarge.</summary>
    public Font? Font { get; set; }

    public float FontScale { get; set; } = 1f;

    /// <summary>Цвет (null — Theme.Text).</summary>
    public Color? Color { get; set; }

    /// <summary>Выравнивание текста внутри прямоугольника по горизонтали.</summary>
    public TextAlign Align { get; set; } = TextAlign.Left;

    protected override Vector2 MeasureContent()
    {
        var font = ResolveFont(Font);
        Vector2 size = font.MeasureString(Text, FontScale);
        return new Vector2(MathF.Ceiling(size.X), MathF.Max(size.Y, font.LineHeight * FontScale));
    }

    protected override void Draw(SpriteBatch sprites)
    {
        if (string.IsNullOrEmpty(Text))
            return;
        var font = ResolveFont(Font);
        Vector2 size = font.MeasureString(Text, FontScale);
        float x = Align switch
        {
            TextAlign.Center => Rect.X + (Rect.Width - size.X) / 2f,
            TextAlign.Right => Rect.Right - size.X,
            _ => Rect.X,
        };
        float y = Rect.Y + (Rect.Height - size.Y) / 2f;
        var color = IsEnabledInHierarchy ? Color ?? Theme.Text : Theme.TextMuted;
        sprites.DrawString(font, Text, Snap(new Vector2(x, y)), Fade(color), FontScale, Align);
    }
}

/// <summary>
/// Кнопка с текстом. Нажатие — событие Clicked:
///   menu.Add(new Button("Играть", () => Game.LoadScene(new LevelScene())));
/// Без заданного Size подстраивается под текст.
/// </summary>
public class Button : UIElement
{
    public Button()
    {
    }

    public Button(string text, Action? onClick = null)
    {
        Text = text;
        if (onClick is not null)
            Clicked += onClick;
    }

    /// <summary>Нажали (и отпустили) кнопку.</summary>
    public event Action? Clicked;

    public string Text { get; set; } = "";

    public Font? Font { get; set; }

    public float FontScale { get; set; } = 1f;

    /// <summary>Свой цвет кнопки (null — из темы). При наведении светлеет, при нажатии темнеет.</summary>
    public Color? Background { get; set; }

    /// <summary>Цвет текста (null — Theme.Text).</summary>
    public Color? TextColor { get; set; }

    public float? CornerRadius { get; set; }

    /// <summary>Отступы текста от краёв (для размера «по тексту»).</summary>
    public Vector2 Padding { get; set; } = new(20f, 10f);

    protected internal override bool IsInteractive => true;

    protected internal override CursorShape HoverCursor => CursorShape.Hand;

    /// <summary>Нажать кнопку из кода (как будто кликнули).</summary>
    public void Click()
    {
        if (IsEnabledInHierarchy)
            OnClick();
    }

    protected internal override void OnClick()
    {
        PlayClickSound();
        CpuProfiler.InvokeEvent(Clicked);
    }

    protected override Vector2 MeasureContent()
    {
        var font = ResolveFont(Font);
        Vector2 text = font.MeasureString(Text, FontScale);
        return new Vector2(MathF.Ceiling(text.X) + Padding.X * 2f, MathF.Max(text.Y, font.LineHeight * FontScale) + Padding.Y * 2f);
    }

    protected override void Draw(SpriteBatch sprites)
    {
        var theme = Theme;
        bool enabled = IsEnabledInHierarchy;
        bool pressed = IsPressed && IsHovered;

        Color background;
        if (!enabled)
            background = theme.Disabled;
        else if (Background is { } custom)
            background = pressed ? Darken(custom, 0.2f) : IsHovered ? Lighten(custom, 0.12f) : custom;
        else
            background = pressed ? theme.ButtonPressed : IsHovered ? theme.ButtonHover : theme.Button;

        DrawRounded(sprites, Rect, background, CornerRadius ?? theme.CornerRadius);

        if (string.IsNullOrEmpty(Text))
            return;
        var font = ResolveFont(Font);
        Vector2 size = font.MeasureString(Text, FontScale);
        var position = new Vector2(Rect.X + (Rect.Width - size.X) / 2f, Rect.Y + (Rect.Height - size.Y) / 2f + (pressed ? 1f : 0f));
        var color = enabled ? TextColor ?? theme.Text : theme.TextMuted;
        sprites.DrawString(font, Text, Snap(position), Fade(color), FontScale, TextAlign.Center);
    }
}

/// <summary>Картинка. Без заданного Size — по размеру текстуры (или кадра Source).</summary>
public class Image : UIElement
{
    public Image()
    {
        BlocksMouse = false;
    }

    public Image(Texture texture) : this()
    {
        Texture = texture;
    }

    public Texture? Texture { get; set; }

    /// <summary>Кусок текстуры (кадр атласа), null — вся.</summary>
    public RectInt? Source { get; set; }

    public Color Color { get; set; } = Color.White;

    /// <summary>Сохранять пропорции (вписать в прямоугольник), иначе растянуть.</summary>
    public bool PreserveAspect { get; set; } = true;

    protected override Vector2 MeasureContent()
    {
        if (Texture is null)
            return Vector2.Zero;
        return Source is { } source ? new Vector2(source.Width, source.Height) : new Vector2(Texture.Width, Texture.Height);
    }

    protected override void Draw(SpriteBatch sprites)
    {
        if (Texture is null || Rect.Width <= 0f || Rect.Height <= 0f)
            return;
        Vector2 sourceSize = MeasureContent();
        Vector2 scale = new(Rect.Width / sourceSize.X, Rect.Height / sourceSize.Y);
        Vector2 position = new(Rect.X, Rect.Y);
        if (PreserveAspect)
        {
            float uniform = MathF.Min(scale.X, scale.Y);
            scale = new Vector2(uniform);
            position += (new Vector2(Rect.Width, Rect.Height) - sourceSize * uniform) / 2f;
        }
        sprites.Draw(Texture, position, Source, Fade(Color), 0f, Vector2.Zero, scale);
    }
}

/// <summary>Полоска заполнения (здоровье, загрузка). Value — от 0 до 1.</summary>
public class ProgressBar : UIElement
{
    private float _value;

    public ProgressBar()
    {
        BlocksMouse = false;
    }

    public float Value
    {
        get => _value;
        set => _value = Math.Clamp(value, 0f, 1f);
    }

    /// <summary>Цвет заполнения (null — Theme.Accent).</summary>
    public Color? FillColor { get; set; }

    /// <summary>Цвет фона (null — Theme.Track).</summary>
    public Color? BackgroundColor { get; set; }

    public float? CornerRadius { get; set; }

    protected override Vector2 MeasureContent() => new(200f, 12f);

    protected override void Draw(SpriteBatch sprites)
    {
        float radius = CornerRadius ?? MathF.Min(Theme.CornerRadius, Rect.Height / 2f);
        DrawRounded(sprites, Rect, BackgroundColor ?? Theme.Track, radius);
        if (_value > 0f)
            DrawRounded(sprites, Rect with { Width = Rect.Width * _value }, FillColor ?? Theme.Accent, radius);
    }
}

/// <summary>
/// Ползунок: значение от Min до Max, тянется мышью, крутится колесом.
/// Step > 0 — значение с шагом (например, 1 для целых).
/// </summary>
public class Slider : UIElement
{
    private const float KnobRadius = 9f;
    private float _min;
    private float _max = 1f;
    private float _value;

    /// <summary>Значение изменилось (мышью, колесом или из кода через Value).</summary>
    public event Action<float>? ValueChanged;

    public float Min
    {
        get => _min;
        set
        {
            _min = value;
            SetValueWithoutNotify(_value);
        }
    }

    public float Max
    {
        get => _max;
        set
        {
            _max = value;
            SetValueWithoutNotify(_value);
        }
    }

    /// <summary>Шаг значения (0 — плавно).</summary>
    public float Step { get; set; }

    public float Value
    {
        get => _value;
        set
        {
            float previous = _value;
            SetValueWithoutNotify(value);
            if (_value != previous)
                CpuProfiler.InvokeEvent(ValueChanged, _value);
        }
    }

    /// <summary>Значение от 0 до 1.</summary>
    public float NormalizedValue => _max > _min ? (_value - _min) / (_max - _min) : 0f;

    /// <summary>Поставить значение без события ValueChanged (например, при загрузке настроек).</summary>
    public void SetValueWithoutNotify(float value)
    {
        float low = MathF.Min(_min, _max);
        float high = MathF.Max(_min, _max);
        value = Math.Clamp(value, low, high);
        if (Step > 0f)
            value = Math.Clamp(_min + MathF.Round((value - _min) / Step) * Step, low, high);
        _value = value;
    }

    protected internal override bool IsInteractive => true;

    protected internal override CursorShape HoverCursor => CursorShape.Hand;

    protected override Vector2 MeasureContent() => new(220f, 28f);

    protected internal override void OnMouseDown(Vector2 position) => SetFromMouse(position.X);

    protected internal override void OnMouseDrag(Vector2 position) => SetFromMouse(position.X);

    protected internal override void OnScroll(float delta)
    {
        float step = Step > 0f ? Step : (_max - _min) / 20f;
        Value += delta * step;
    }

    private void SetFromMouse(float x)
    {
        float left = Rect.X + KnobRadius;
        float width = MathF.Max(1f, Rect.Width - KnobRadius * 2f);
        float t = Math.Clamp((x - left) / width, 0f, 1f);
        Value = _min + (_max - _min) * t;
    }

    protected override void Draw(SpriteBatch sprites)
    {
        var theme = Theme;
        bool enabled = IsEnabledInHierarchy;
        float left = Rect.X + KnobRadius;
        float width = MathF.Max(1f, Rect.Width - KnobRadius * 2f);
        float centerY = Rect.Y + Rect.Height / 2f;
        const float trackHeight = 6f;

        var track = new RectF(left, centerY - trackHeight / 2f, width, trackHeight);
        DrawRounded(sprites, track, theme.Track, trackHeight / 2f);

        float knobX = left + width * NormalizedValue;
        var accent = enabled ? theme.Accent : theme.Disabled;
        if (knobX > left)
            DrawRounded(sprites, track with { Width = knobX - left }, accent, trackHeight / 2f);

        float radius = KnobRadius + (IsHovered || IsPressed ? 1.5f : 0f);
        var knobColor = !enabled ? theme.TextMuted : IsPressed ? Lighten(theme.Accent, 0.5f) : theme.Text;
        DrawCircle(sprites, new Vector2(knobX, centerY), radius, knobColor);
    }
}

/// <summary>
/// Переключатель «вкл/выкл» с подписью слева (как в настройках телефона).
/// Изменение — событие Changed.
/// </summary>
public class Toggle : UIElement
{
    private const float SwitchWidth = 44f;
    private const float SwitchHeight = 24f;
    private bool _isOn;
    private float _knob = -1f; // положение ручки 0..1 для плавной анимации

    public Toggle()
    {
    }

    public Toggle(string text, bool isOn = false, Action<bool>? onChanged = null)
    {
        Text = text;
        _isOn = isOn;
        if (onChanged is not null)
            Changed += onChanged;
    }

    /// <summary>Переключили (мышью или из кода через IsOn).</summary>
    public event Action<bool>? Changed;

    public string Text { get; set; } = "";

    public Font? Font { get; set; }

    public float FontScale { get; set; } = 1f;

    public bool IsOn
    {
        get => _isOn;
        set
        {
            if (_isOn == value)
                return;
            _isOn = value;
            CpuProfiler.InvokeEvent(Changed, value);
        }
    }

    /// <summary>Поставить состояние без события Changed и без анимации.</summary>
    public void SetIsOnWithoutNotify(bool value)
    {
        _isOn = value;
        _knob = value ? 1f : 0f;
    }

    protected internal override bool IsInteractive => true;

    protected internal override CursorShape HoverCursor => CursorShape.Hand;

    protected internal override void OnClick()
    {
        PlayClickSound();
        IsOn = !IsOn;
    }

    protected internal override void OnUpdate(float dt)
    {
        float target = _isOn ? 1f : 0f;
        if (_knob < 0f)
            _knob = target;
        float step = dt * 8f;
        _knob = _knob < target ? MathF.Min(target, _knob + step) : MathF.Max(target, _knob - step);
    }

    protected override Vector2 MeasureContent()
    {
        var font = ResolveFont(Font);
        Vector2 text = string.IsNullOrEmpty(Text) ? Vector2.Zero : font.MeasureString(Text, FontScale);
        float gap = text.X > 0f ? 16f : 0f;
        return new Vector2(MathF.Ceiling(text.X) + gap + SwitchWidth, MathF.Max(text.Y, SwitchHeight) + 8f);
    }

    protected override void Draw(SpriteBatch sprites)
    {
        var theme = Theme;
        bool enabled = IsEnabledInHierarchy;
        float centerY = Rect.Y + Rect.Height / 2f;

        if (!string.IsNullOrEmpty(Text))
        {
            var font = ResolveFont(Font);
            Vector2 size = font.MeasureString(Text, FontScale);
            sprites.DrawString(font, Text, Snap(new Vector2(Rect.X, centerY - size.Y / 2f)),
                Fade(enabled ? theme.Text : theme.TextMuted), FontScale);
        }

        float knob = _knob < 0f ? (_isOn ? 1f : 0f) : _knob;
        var track = new RectF(Rect.Right - SwitchWidth, centerY - SwitchHeight / 2f, SwitchWidth, SwitchHeight);
        var trackColor = enabled ? Color.Lerp(theme.Track, theme.Accent, knob) : theme.Disabled;
        if (IsHovered)
            trackColor = Lighten(trackColor, 0.1f);
        DrawRounded(sprites, track, trackColor, SwitchHeight / 2f);

        const float knobRadius = 9f;
        float knobX = track.X + SwitchHeight / 2f + knob * (SwitchWidth - SwitchHeight);
        DrawCircle(sprites, new Vector2(knobX, centerY), knobRadius, enabled ? theme.Text : theme.TextMuted);
    }
}
