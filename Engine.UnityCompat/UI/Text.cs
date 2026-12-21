using Engine.Graphics;
using Matrix = System.Numerics.Matrix3x2;

namespace UnityEngine.UI;

/// <summary>
/// Текст интерфейса (Legacy Text) шрифтом движка: text, fontSize, color, alignment, перенос строк,
/// resizeTextForBestFit. Шрифт по умолчанию — встроенный (латиница и кириллица). Rich text-теги вырезаются.
/// </summary>
public class Text : MaskableGraphic
{
    private string _text = "";

    public Text()
    {
        color = new Color(50f / 255f, 50f / 255f, 50f / 255f, 1f);
    }

    public virtual string text
    {
        get => _text;
        set => _text = value ?? "";
    }

    public Font font { get; set; }

    public int fontSize { get; set; } = 14;

    public FontStyle fontStyle { get; set; } = FontStyle.Normal;

    public float lineSpacing { get; set; } = 1f;

    public bool supportRichText { get; set; } = true;

    public TextAnchor alignment { get; set; } = TextAnchor.UpperLeft;

    public bool alignByGeometry { get; set; }

    public HorizontalWrapMode horizontalOverflow { get; set; } = HorizontalWrapMode.Wrap;

    public VerticalWrapMode verticalOverflow { get; set; } = VerticalWrapMode.Truncate;

    /// <summary>Уменьшать шрифт, пока текст не влезет (от resizeTextMaxSize до resizeTextMinSize).</summary>
    public bool resizeTextForBestFit { get; set; }

    public int resizeTextMinSize { get; set; } = 10;

    public int resizeTextMaxSize { get; set; } = 40;

    public float preferredWidth => TextLayout.Measure(font, _text, fontSize, lineSpacing, supportRichText, 0f).x;

    public float preferredHeight =>
        TextLayout.Measure(font, _text, fontSize, lineSpacing, supportRichText, Wrap ? rectTransform.rect.width : 0f).y;

    private bool Wrap => horizontalOverflow == HorizontalWrapMode.Wrap;

    internal override Vector2 PreferredSize(float widthLimit) =>
        TextLayout.Measure(font, _text, fontSize, lineSpacing, supportRichText, Wrap ? widthLimit : 0f);

    internal override void Draw(SpriteBatch batch, Matrix matrix, float groupAlpha)
    {
        var color = FinalColor(groupAlpha);
        if (color.A <= 0f || string.IsNullOrEmpty(_text))
            return;
        Rect rect = rectTransform.rect;
        float size = fontSize;
        if (resizeTextForBestFit)
            size = BestFit(rect, resizeTextMinSize, resizeTextMaxSize);
        int index = (int)alignment;
        TextLayout.Draw(batch, matrix, rect, font, _text, size, index % 3, index / 3, Wrap, lineSpacing, supportRichText,
            fontStyle is FontStyle.Bold or FontStyle.BoldAndItalic, color);
    }

    private float BestFit(Rect rect, float min, float max)
    {
        for (float size = max; size > min; size -= 1f)
        {
            var measured = TextLayout.Measure(font, _text, size, lineSpacing, supportRichText, Wrap ? rect.width : 0f);
            if (measured.x <= rect.width + 0.5f && measured.y <= rect.height + 0.5f)
                return size;
        }
        return min;
    }
}
