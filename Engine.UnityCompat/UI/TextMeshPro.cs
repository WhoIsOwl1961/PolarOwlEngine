using System;
using System.Globalization;
using System.Text.RegularExpressions;
using Engine.Graphics;
using UnityEngine;
using UnityEngine.UI;
using Matrix = System.Numerics.Matrix3x2;

namespace TMPro;

/// <summary>Выравнивание TextMeshPro.</summary>
public enum TextAlignmentOptions
{
    TopLeft = 257,
    Top = 258,
    TopRight = 260,
    TopJustified = 264,
    Left = 513,
    Center = 514,
    Right = 516,
    Justified = 520,
    BottomLeft = 1025,
    Bottom = 1026,
    BottomRight = 1028,
    BaselineLeft = 2049,
    Baseline = 2050,
    BaselineRight = 2052,
    MidlineLeft = 4097,
    Midline = 4098,
    MidlineRight = 4100,
    CaplineLeft = 8193,
    Capline = 8194,
    CaplineRight = 8196,
}

[Flags]
public enum FontStyles
{
    Normal = 0,
    Bold = 1,
    Italic = 2,
    Underline = 4,
    LowerCase = 8,
    UpperCase = 16,
    SmallCaps = 32,
    Strikethrough = 64,
    Superscript = 128,
    Subscript = 256,
    Highlight = 512,
}

public enum TextOverflowModes
{
    Overflow = 0,
    Ellipsis = 1,
    Masking = 2,
    Truncate = 3,
    ScrollRect = 4,
    Page = 5,
    Linked = 6,
}

public enum TextWrappingModes
{
    NoWrap = 0,
    Normal = 1,
    PreserveWhitespace = 2,
    PreserveWhitespaceNoWrap = 3,
}

/// <summary>Шрифт TextMeshPro (здесь — обёртка над шрифтом движка).</summary>
public class TMP_FontAsset : UnityEngine.Object
{
    public UnityEngine.Font sourceFontFile { get; set; }

    public static TMP_FontAsset CreateFontAsset(UnityEngine.Font font) => new() { sourceFontFile = font, name = font?.name ?? "Default" };
}

/// <summary>Основа текста TextMeshPro.</summary>
public abstract class TMP_Text : MaskableGraphic
{
    private static readonly Regex Placeholder = new(@"\{(\d+)(?::([^}]*))?\}", RegexOptions.Compiled);
    private string _text = "";

    public virtual string text
    {
        get => _text;
        set => _text = value ?? "";
    }

    public TMP_FontAsset font { get; set; }

    /// <summary>Размер шрифта (у TextMeshProUGUI по умолчанию 36).</summary>
    public float fontSize { get; set; } = 36f;

    public FontStyles fontStyle { get; set; } = FontStyles.Normal;

    public TextAlignmentOptions alignment { get; set; } = TextAlignmentOptions.TopLeft;

    public TextAlignmentOptions horizontalAlignment
    {
        get => alignment;
        set => alignment = value;
    }

    /// <summary>Перенос по словам.</summary>
    public bool enableWordWrapping { get; set; } = true;

    public TextWrappingModes textWrappingMode
    {
        get => enableWordWrapping ? TextWrappingModes.Normal : TextWrappingModes.NoWrap;
        set => enableWordWrapping = value is TextWrappingModes.Normal or TextWrappingModes.PreserveWhitespace;
    }

    public TextOverflowModes overflowMode { get; set; } = TextOverflowModes.Overflow;

    /// <summary>Подбирать размер шрифта между fontSizeMin и fontSizeMax, чтобы текст влез.</summary>
    public bool enableAutoSizing { get; set; }

    public float fontSizeMin { get; set; } = 18f;

    public float fontSizeMax { get; set; } = 72f;

    /// <summary>Добавка к межстрочному интервалу (в сотых долях em, как в TMP).</summary>
    public float lineSpacing { get; set; }

    public float characterSpacing { get; set; }

    public float wordSpacing { get; set; }

    public bool richText { get; set; } = true;

    public bool isRightToLeftText { get; set; }

    public Vector4 margin { get; set; }

    public Color32 faceColor
    {
        get => color;
        set => color = value;
    }

    public float alpha
    {
        get => color.a;
        set
        {
            var c = color;
            c.a = value;
            color = c;
        }
    }

    public float preferredWidth => TextLayout.Measure(null, ShownText, fontSize, LineSpacingFactor, richText, 0f).x;

    public float preferredHeight =>
        TextLayout.Measure(null, ShownText, fontSize, LineSpacingFactor, richText, enableWordWrapping ? rectTransform.rect.width : 0f).y;

    public int maxVisibleCharacters { get; set; } = 99999;

    /// <summary>Сколько символов в тексте (без тегов).</summary>
    public int characterCount => TextLayout.Clean(_text, richText).Length;

    public void SetText(string sourceText) => text = sourceText;

    public void SetText(string sourceText, bool syncTextInputBox) => text = sourceText;

    /// <summary>SetText("Очки: {0}", score) — как в TMP: {0}, {1:2} (2 знака после запятой).</summary>
    public void SetText(string sourceText, float arg0) => text = Format(sourceText, arg0, 0f, 0f);

    public void SetText(string sourceText, float arg0, float arg1) => text = Format(sourceText, arg0, arg1, 0f);

    public void SetText(string sourceText, float arg0, float arg1, float arg2) => text = Format(sourceText, arg0, arg1, arg2);

    public void ForceMeshUpdate(bool ignoreActiveState = false, bool forceTextReparsing = false)
    {
    }

    public string GetParsedText() => TextLayout.Clean(_text, richText);

    public Vector2 GetPreferredValues() => TextLayout.Measure(null, ShownText, fontSize, LineSpacingFactor, richText, 0f);

    public Vector2 GetPreferredValues(string text) => TextLayout.Measure(null, text, fontSize, LineSpacingFactor, richText, 0f);

    private string ShownText
    {
        get
        {
            string shown = maxVisibleCharacters < _text.Length ? _text[..Math.Max(0, maxVisibleCharacters)] : _text;
            if ((fontStyle & FontStyles.UpperCase) != 0)
                shown = shown.ToUpperInvariant();
            else if ((fontStyle & FontStyles.LowerCase) != 0)
                shown = shown.ToLowerInvariant();
            return shown;
        }
    }

    private float LineSpacingFactor => 1f + lineSpacing / 100f;

    internal override Vector2 PreferredSize(float widthLimit) =>
        TextLayout.Measure(null, ShownText, fontSize, LineSpacingFactor, richText, enableWordWrapping ? widthLimit : 0f);

    internal override void Draw(SpriteBatch batch, Matrix matrix, float groupAlpha)
    {
        var color = FinalColor(groupAlpha);
        string shown = ShownText;
        if (color.A <= 0f || shown.Length == 0)
            return;
        Rect rect = rectTransform.rect;
        var m = margin;
        rect = new Rect(rect.xMin + m.x, rect.yMin + m.w, rect.width - m.x - m.z, rect.height - m.y - m.w);

        float size = fontSize;
        if (enableAutoSizing)
        {
            size = fontSizeMin;
            for (float candidate = fontSizeMax; candidate > fontSizeMin; candidate -= 1f)
            {
                var measured = TextLayout.Measure(null, shown, candidate, LineSpacingFactor, richText, enableWordWrapping ? rect.width : 0f);
                if (measured.x <= rect.width + 0.5f && measured.y <= rect.height + 0.5f)
                {
                    size = candidate;
                    break;
                }
            }
        }

        int value = (int)alignment;
        int horizontal = (value & 0xFF) switch
        {
            2 => 1,
            4 => 2,
            _ => 0,
        };
        int vertical = (value >> 8) switch
        {
            1 => 0,
            4 => 2,
            _ => 1,
        };
        TextLayout.Draw(batch, matrix, rect, font?.sourceFontFile, shown, size, horizontal, vertical, enableWordWrapping,
            LineSpacingFactor, richText, (fontStyle & FontStyles.Bold) != 0, color);
    }

    private static string Format(string source, float arg0, float arg1, float arg2)
    {
        if (string.IsNullOrEmpty(source))
            return "";
        return Placeholder.Replace(source, match =>
        {
            int index = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
            float value = index switch
            {
                0 => arg0,
                1 => arg1,
                _ => arg2,
            };
            string digits = match.Groups[2].Value;
            return int.TryParse(digits, NumberStyles.Integer, CultureInfo.InvariantCulture, out int decimals)
                ? value.ToString("F" + decimals, CultureInfo.InvariantCulture)
                : value.ToString(CultureInfo.InvariantCulture);
        });
    }
}

/// <summary>Текст TextMeshPro для интерфейса (рисуется шрифтом движка).</summary>
public class TextMeshProUGUI : TMP_Text
{
}

/// <summary>Текст TextMeshPro в мире: используй TextMeshProUGUI на Canvas в режиме WorldSpace.</summary>
public class TextMeshPro : TMP_Text
{
}
