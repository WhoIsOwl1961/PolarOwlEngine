using System.Numerics;
using Engine.Graphics;
using Engine.Input;

namespace Engine.UI;

/// <summary>
/// Поле ввода текста в одну строку. Клик — фокус (игра перестаёт получать клавиши), Enter — Submitted,
/// Esc или клик мимо — выход из поля. Стрелки, Home/End, Backspace/Delete, Ctrl+V — вставка, Ctrl+C — копировать всё.
/// Печатает с учётом раскладки (русский, английский) и Shift.
/// </summary>
public class TextBox : UIElement
{
    private string _text = "";
    private int _caret;
    private float _scroll;
    private float _blink;

    /// <summary>Текст изменился (при каждом символе).</summary>
    public event Action<string>? TextChanged;

    /// <summary>Нажат Enter.</summary>
    public event Action<string>? Submitted;

    public string Text
    {
        get => _text;
        set
        {
            string clean = Clean(value ?? "");
            if (MaxLength > 0 && clean.Length > MaxLength)
                clean = clean[..MaxLength];
            if (clean == _text)
                return;
            _text = clean;
            _caret = _text.Length;
            CpuProfiler.InvokeEvent(TextChanged, _text);
        }
    }

    /// <summary>Серый текст-подсказка, пока поле пустое.</summary>
    public string Placeholder { get; set; } = "";

    /// <summary>Максимум символов (0 — без ограничения).</summary>
    public int MaxLength { get; set; } = 64;

    public Font? Font { get; set; }

    public float FontScale { get; set; } = 1f;

    /// <summary>Снимать фокус после Enter.</summary>
    public bool ClearFocusOnSubmit { get; set; } = true;

    /// <summary>Позиция текстового курсора (0 — перед первым символом).</summary>
    public int CaretIndex => _caret;

    /// <summary>Отступ текста от краёв поля.</summary>
    public float PaddingX { get; set; } = 10f;

    protected internal override bool IsInteractive => true;

    protected internal override bool IsFocusable => true;

    protected internal override CursorShape HoverCursor => CursorShape.IBeam;

    protected override Vector2 MeasureContent()
    {
        var font = ResolveFont(Font);
        return new Vector2(240f, font.LineHeight * FontScale + 16f);
    }

    protected internal override void OnFocusGained() => _blink = 0f;

    protected internal override void OnMouseDown(Vector2 position)
    {
        _caret = IndexFromX(position.X);
        _blink = 0f;
    }

    protected internal override void OnKeyboard(UIKeyboard keyboard, float dt)
    {
        _blink += dt;

        if (keyboard.Ctrl)
        {
            if (keyboard.WasPressed(Key.V))
                Insert(Clean(keyboard.Clipboard));
            if (keyboard.WasPressed(Key.C))
                keyboard.Clipboard = _text;
        }
        else if (keyboard.TypedCharacters.Count > 0)
        {
            Insert(string.Concat(keyboard.TypedCharacters));
        }

        if (keyboard.WasPressedOrRepeated(Key.Backspace) && _caret > 0)
        {
            int start = keyboard.Ctrl ? WordStart(_caret) : PreviousIndex(_caret);
            Remove(start, _caret - start);
            _caret = start;
        }
        if (keyboard.WasPressedOrRepeated(Key.Delete) && _caret < _text.Length)
            Remove(_caret, NextIndex(_caret) - _caret);
        if (keyboard.WasPressedOrRepeated(Key.Left))
            MoveCaret(keyboard.Ctrl ? WordStart(_caret) : PreviousIndex(_caret));
        if (keyboard.WasPressedOrRepeated(Key.Right))
            MoveCaret(NextIndex(_caret));
        if (keyboard.WasPressed(Key.Home))
            MoveCaret(0);
        if (keyboard.WasPressed(Key.End))
            MoveCaret(_text.Length);

        if (keyboard.WasPressed(Key.Enter) || keyboard.WasPressed(Key.KeypadEnter))
        {
            CpuProfiler.InvokeEvent(Submitted, _text);
            if (ClearFocusOnSubmit)
                Canvas?.Focus(null);
        }
        else if (keyboard.WasPressed(Key.Escape))
        {
            Canvas?.Focus(null);
        }
    }

    protected override void Draw(SpriteBatch sprites)
    {
        var theme = Theme;
        bool focused = IsFocused;
        bool enabled = IsEnabledInHierarchy;
        float radius = theme.CornerRadius;

        // Рамка: акцентная в фокусе, светлее при наведении.
        var border = focused ? theme.Accent : IsHovered ? theme.ButtonHover : theme.Button;
        DrawRounded(sprites, Rect, enabled ? border : theme.Disabled, radius);
        var inner = new RectF(Rect.X + 2f, Rect.Y + 2f, Rect.Width - 4f, Rect.Height - 4f);
        DrawRounded(sprites, inner, theme.Field, MathF.Max(0f, radius - 2f));

        var font = ResolveFont(Font);
        float left = Rect.X + PaddingX;
        float right = Rect.Right - PaddingX;
        float width = MathF.Max(1f, right - left);
        float lineHeight = font.LineHeight * FontScale;
        float top = MathF.Round(Rect.Y + (Rect.Height - lineHeight) / 2f);

        if (_text.Length == 0)
        {
            if (!focused && Placeholder.Length > 0)
                DrawClipped(sprites, font, Placeholder, left, right, top, 0f, Fade(theme.TextMuted));
        }
        else
        {
            // Прокрутка: курсор всегда виден, хвост длинного текста не уезжает.
            float caretX = Advance(0, _caret);
            float total = Advance(0, _text.Length);
            if (caretX - _scroll > width)
                _scroll = caretX - width;
            if (caretX - _scroll < 0f)
                _scroll = caretX;
            _scroll = Math.Clamp(_scroll, 0f, MathF.Max(0f, total - width));
            DrawClipped(sprites, font, _text, left, right, top, _scroll, Fade(enabled ? theme.Text : theme.TextMuted));
        }

        if (focused && _blink % 1f < 0.55f)
        {
            float x = MathF.Round(left + Advance(0, _caret) - _scroll);
            sprites.DrawRect(new RectF(x, top + 2f, 2f, lineHeight - 4f), Fade(theme.Text));
        }
    }

    private void DrawClipped(SpriteBatch sprites, Font font, string text, float left, float right, float top, float scroll, Color color)
    {
        // Рисуем только буквы, целиком помещающиеся в поле: так длинный текст не вылезает за края.
        float x = left - scroll;
        var scale = new Vector2(FontScale);
        foreach (char c in text)
        {
            var glyph = font.GetGlyph(c);
            float advance = glyph.Advance * FontScale;
            if (x >= left - 0.5f && x + advance <= right + 0.5f && glyph.Source.Width > 0)
            {
                var position = new Vector2(MathF.Round(x + glyph.OffsetX * FontScale), top + glyph.OffsetY * FontScale);
                sprites.Draw(font.Texture, position, glyph.Source, color, 0f, Vector2.Zero, scale);
            }
            x += advance;
            if (x > right)
                break;
        }
    }

    private float Advance(int from, int to)
    {
        var font = ResolveFont(Font);
        float width = 0f;
        for (int i = from; i < to && i < _text.Length; i++)
            width += font.GetGlyph(_text[i]).Advance;
        return width * FontScale;
    }

    private int IndexFromX(float x)
    {
        var font = ResolveFont(Font);
        float local = x - (Rect.X + PaddingX) + _scroll;
        float position = 0f;
        for (int i = 0; i < _text.Length; i++)
        {
            float advance = font.GetGlyph(_text[i]).Advance * FontScale;
            if (local < position + advance / 2f)
                return i;
            position += advance;
        }
        return _text.Length;
    }

    private void Insert(string value)
    {
        if (value.Length == 0)
            return;
        if (MaxLength > 0)
        {
            int room = MaxLength - _text.Length;
            if (room <= 0)
                return;
            if (value.Length > room)
                value = value[..room];
        }
        _text = _text.Insert(_caret, value);
        _caret += value.Length;
        _blink = 0f;
        CpuProfiler.InvokeEvent(TextChanged, _text);
    }

    private void Remove(int start, int count)
    {
        if (count <= 0)
            return;
        _text = _text.Remove(start, count);
        _blink = 0f;
        CpuProfiler.InvokeEvent(TextChanged, _text);
    }

    private void MoveCaret(int index)
    {
        _caret = Math.Clamp(index, 0, _text.Length);
        _blink = 0f;
    }

    // Суррогатные пары (эмодзи) — один символ из двух char: курсор их не разрезает.
    private int PreviousIndex(int index)
    {
        if (index <= 0)
            return 0;
        if (index >= 2 && char.IsLowSurrogate(_text[index - 1]) && char.IsHighSurrogate(_text[index - 2]))
            return index - 2;
        return index - 1;
    }

    private int NextIndex(int index)
    {
        if (index >= _text.Length)
            return _text.Length;
        if (index + 1 < _text.Length && char.IsHighSurrogate(_text[index]) && char.IsLowSurrogate(_text[index + 1]))
            return index + 2;
        return index + 1;
    }

    private int WordStart(int index)
    {
        int i = index;
        while (i > 0 && char.IsWhiteSpace(_text[i - 1]))
            i--;
        while (i > 0 && !char.IsWhiteSpace(_text[i - 1]))
            i--;
        return i;
    }

    private static string Clean(string value)
    {
        // Поле однострочное: переносы и табуляции — в пробелы.
        if (value.AsSpan().IndexOfAny('\r', '\n', '\t') < 0)
            return value;
        return value.Replace("\r\n", " ").Replace('\r', ' ').Replace('\n', ' ').Replace('\t', ' ');
    }
}
