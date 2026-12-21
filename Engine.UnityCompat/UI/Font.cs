using System;
using System.Collections.Generic;
using System.Text;
using System.Text.RegularExpressions;
using Engine.Graphics;
using EngineColor = Engine.Graphics.Color;
using EngineFont = Engine.Graphics.Font;
using Matrix = System.Numerics.Matrix3x2;

namespace UnityEngine;

/// <summary>Выравнивание текста (UI.Text).</summary>
public enum TextAnchor
{
    UpperLeft = 0,
    UpperCenter = 1,
    UpperRight = 2,
    MiddleLeft = 3,
    MiddleCenter = 4,
    MiddleRight = 5,
    LowerLeft = 6,
    LowerCenter = 7,
    LowerRight = 8,
}

public enum FontStyle
{
    Normal = 0,
    Bold = 1,
    Italic = 2,
    BoldAndItalic = 3,
}

public enum HorizontalWrapMode
{
    Wrap = 0,
    Overflow = 1,
}

public enum VerticalWrapMode
{
    Truncate = 0,
    Overflow = 1,
}

/// <summary>
/// Шрифт. По умолчанию — встроенный шрифт движка (DejaVu Sans, латиница и кириллица):
/// Resources.GetBuiltinResource&lt;Font&gt;("LegacyRuntime.ttf") или просто не задавать font у Text.
/// Свой шрифт — .json из Tools/bake_font.py через Resources.Load&lt;Font&gt;("Fonts/имя").
/// </summary>
public sealed class Font : Object
{
    public Font()
    {
        name = "Default";
    }

    public Font(string name)
    {
        this.name = name;
    }

    internal Font(EngineFont native, string name)
    {
        Native = native;
        this.name = name;
    }

    /// <summary>Шрифт движка (null — встроенный).</summary>
    public EngineFont Native { get; }

    public int fontSize => Native?.Size ?? 20;

    public int lineHeight => Native?.LineHeight ?? 24;

    public bool dynamic => Native is null;

    public static Font CreateDynamicFontFromOSFont(string fontname, int size) => new(fontname);

    public static Font CreateDynamicFontFromOSFont(string[] fontnames, int size) => new(fontnames is { Length: > 0 } ? fontnames[0] : "Default");

    public static string[] GetOSInstalledFontNames() => new[] { "Default" };

    public bool HasCharacter(char c) => TextLayout.PickFont(this, 20f)?.TryGetGlyph(c, out _) ?? false;

    public void RequestCharactersInTexture(string characters, int size = 0, FontStyle style = FontStyle.Normal)
    {
    }
}

/// <summary>Раскладка и рисование текста шрифтом движка (общая для UI.Text и TextMeshProUGUI).</summary>
internal static class TextLayout
{
    private static readonly Regex Tags = new("<[^>]*>", RegexOptions.Compiled);

    /// <summary>Шрифт движка нужного размера: свой или встроенный (20 или 40 пикселей — что ближе).</summary>
    public static EngineFont PickFont(Font font, float size)
    {
        if (font?.Native is { } native)
            return native;
        var content = UnityRuntime.Game?.Content;
        if (content is null)
            return null;
        return size > 26f ? content.DefaultFontLarge : content.DefaultFont;
    }

    public static string Clean(string text, bool richText)
    {
        if (string.IsNullOrEmpty(text))
            return "";
        text = text.Replace("\r", "");
        return richText ? Tags.Replace(text, "") : text;
    }

    /// <summary>Разбить на строки; wrapWidth ≤ 0 — без переноса по словам.</summary>
    public static List<string> Lines(EngineFont font, string text, float scale, float wrapWidth)
    {
        var result = new List<string>();
        foreach (string paragraph in text.Split('\n'))
        {
            if (wrapWidth <= 0f || Width(font, paragraph, scale) <= wrapWidth)
            {
                result.Add(paragraph);
                continue;
            }
            var line = new StringBuilder();
            foreach (string word in paragraph.Split(' '))
            {
                string candidate = line.Length == 0 ? word : line + " " + word;
                if (line.Length > 0 && Width(font, candidate, scale) > wrapWidth)
                {
                    result.Add(line.ToString());
                    line.Clear();
                    line.Append(word);
                }
                else
                {
                    line.Clear();
                    line.Append(candidate);
                }
                // Слово длиннее строки — режем по буквам.
                while (line.Length > 1 && Width(font, line.ToString(), scale) > wrapWidth)
                {
                    int cut = line.Length - 1;
                    while (cut > 1 && Width(font, line.ToString(0, cut), scale) > wrapWidth)
                        cut--;
                    result.Add(line.ToString(0, cut));
                    line.Remove(0, cut);
                }
            }
            result.Add(line.ToString());
        }
        return result;
    }

    public static float Width(EngineFont font, string line, float scale)
    {
        float width = 0f;
        foreach (char c in line)
            width += font.GetGlyph(c).Advance * scale;
        return width;
    }

    /// <summary>Размер текста (ширина самой длинной строки × высота блока).</summary>
    public static Vector2 Measure(Font font, string text, float fontSize, float lineSpacing, bool richText, float wrapWidth)
    {
        var engineFont = PickFont(font, fontSize);
        if (engineFont is null || fontSize <= 0f)
            return Vector2.zero;
        float scale = fontSize / engineFont.Size;
        var lines = Lines(engineFont, Clean(text, richText), scale, wrapWidth);
        float width = 0f;
        foreach (var line in lines)
            width = MathF.Max(width, Width(engineFont, line, scale));
        return new Vector2(width, lines.Count * engineFont.LineHeight * scale * lineSpacing);
    }

    /// <summary>
    /// Нарисовать текст в прямоугольнике rect (свои координаты, Y вверх).
    /// horizontal: 0 — влево, 1 — центр, 2 — вправо; vertical: 0 — верх, 1 — середина, 2 — низ.
    /// </summary>
    public static void Draw(SpriteBatch batch, Matrix matrix, Rect rect, Font font, string text, float fontSize,
        int horizontal, int vertical, bool wrap, float lineSpacing, bool richText, bool bold, EngineColor color)
    {
        var engineFont = PickFont(font, fontSize);
        if (engineFont is null || fontSize <= 0f || string.IsNullOrEmpty(text))
            return;
        float scale = fontSize / engineFont.Size;
        var lines = Lines(engineFont, Clean(text, richText), scale, wrap ? rect.width : 0f);
        float lineHeight = engineFont.LineHeight * scale * lineSpacing;
        float blockHeight = lines.Count * lineHeight;

        float top = vertical switch
        {
            1 => rect.center.y + blockHeight / 2f,
            2 => rect.yMin + blockHeight,
            _ => rect.yMax,
        };

        var texture = engineFont.Texture;
        foreach (string line in lines)
        {
            float width = Width(engineFont, line, scale);
            float x = horizontal switch
            {
                1 => rect.center.x - width / 2f,
                2 => rect.xMax - width,
                _ => rect.xMin,
            };
            foreach (char c in line)
            {
                var glyph = engineFont.GetGlyph(c);
                if (glyph.Source.Width > 0 && glyph.Source.Height > 0)
                {
                    float left = x + glyph.OffsetX * scale;
                    float glyphTop = top - glyph.OffsetY * scale;
                    float w = glyph.Source.Width * scale;
                    float h = glyph.Source.Height * scale;
                    UI.UIDraw.Quad(batch, texture, glyph.Source, matrix, left, glyphTop, w, h, color);
                    if (bold)
                        UI.UIDraw.Quad(batch, texture, glyph.Source, matrix, left + MathF.Max(0.5f, fontSize / 24f), glyphTop, w, h, color);
                }
                x += glyph.Advance * scale;
            }
            top -= lineHeight;
        }
    }
}
