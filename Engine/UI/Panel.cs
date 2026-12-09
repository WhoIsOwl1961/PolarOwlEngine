using System.Numerics;
using Engine.Graphics;

namespace Engine.UI;

/// <summary>
/// Панель: фон со скруглёнными углами и контейнер для других элементов.
/// Дети раскладываются внутри с отступом Padding по своим Anchor/Pivot/Position.
/// </summary>
public class Panel : UIElement
{
    /// <summary>Цвет фона (null — Theme.Panel).</summary>
    public Color? Background { get; set; }

    /// <summary>Рисовать фон. Панель без фона не перехватывает мышь.</summary>
    public bool ShowBackground { get; set; } = true;

    /// <summary>Скругление углов (null — из темы, 0 — прямые углы).</summary>
    public float? CornerRadius { get; set; }

    /// <summary>Внутренний отступ от краёв до детей.</summary>
    public float Padding { get; set; }

    protected override bool IsHitTestVisible => BlocksMouse && ShowBackground;

    protected override RectF GetContentRect(RectF rect) =>
        new(rect.X + Padding, rect.Y + Padding,
            MathF.Max(0f, rect.Width - Padding * 2f), MathF.Max(0f, rect.Height - Padding * 2f));

    protected override Vector2 MeasureContent()
    {
        // Без заданного размера панель охватывает детей.
        Vector2 size = Vector2.Zero;
        foreach (var child in Children)
        {
            if (!child.Visible || child.Stretch)
                continue;
            Vector2 childSize = child.Measure();
            size = Vector2.Max(size, childSize + new Vector2(MathF.Abs(child.Position.X), MathF.Abs(child.Position.Y)));
        }
        return size + new Vector2(Padding * 2f);
    }

    protected override void Draw(SpriteBatch sprites)
    {
        if (ShowBackground)
            DrawRounded(sprites, Rect, Background ?? Theme.Panel, CornerRadius ?? Theme.CornerRadius);
    }
}

/// <summary>Направление раскладки StackPanel.</summary>
public enum Orientation
{
    Vertical,
    Horizontal,
}

/// <summary>Выравнивание детей поперёк направления StackPanel.</summary>
public enum UIAlign
{
    Start,
    Center,
    End,

    /// <summary>Растянуть на всю ширину (или высоту) панели.</summary>
    Stretch,
}

/// <summary>
/// Панель, которая ставит детей друг за другом: сверху вниз (Vertical) или слева направо (Horizontal).
/// Размер по умолчанию — по содержимому. Готовая основа для меню и списков настроек.
/// Фон по умолчанию выключен — для окна меню поставь ShowBackground = true и Padding.
/// </summary>
public class StackPanel : Panel
{
    public StackPanel()
    {
        ShowBackground = false;
    }

    public Orientation Orientation { get; set; } = Orientation.Vertical;

    /// <summary>Промежуток между детьми.</summary>
    public float Spacing { get; set; } = 8f;

    /// <summary>Выравнивание детей поперёк направления.</summary>
    public UIAlign ChildAlignment { get; set; } = UIAlign.Stretch;

    protected override Vector2 MeasureContent()
    {
        float along = 0f;
        float across = 0f;
        int count = 0;
        foreach (var child in Children)
        {
            if (!child.Visible)
                continue;
            Vector2 size = child.Measure();
            if (Orientation == Orientation.Vertical)
            {
                along += size.Y;
                across = MathF.Max(across, size.X);
            }
            else
            {
                along += size.X;
                across = MathF.Max(across, size.Y);
            }
            count++;
        }
        if (count > 1)
            along += Spacing * (count - 1);

        Vector2 content = Orientation == Orientation.Vertical ? new Vector2(across, along) : new Vector2(along, across);
        return content + new Vector2(Padding * 2f);
    }

    protected override void ArrangeChildren(RectF content)
    {
        float cursor = Orientation == Orientation.Vertical ? content.Y : content.X;
        foreach (var child in Children)
        {
            if (!child.Visible)
                continue;
            Vector2 size = child.Measure();
            bool stretch = child.Stretch || ChildAlignment == UIAlign.Stretch;

            if (Orientation == Orientation.Vertical)
            {
                float width = stretch ? content.Width : size.X;
                float x = content.X + Align(content.Width - width);
                child.Arrange(new RectF(x, cursor, width, size.Y));
                cursor += size.Y + Spacing;
            }
            else
            {
                float height = stretch ? content.Height : size.Y;
                float y = content.Y + Align(content.Height - height);
                child.Arrange(new RectF(cursor, y, size.X, height));
                cursor += size.X + Spacing;
            }
        }
    }

    private float Align(float free) => ChildAlignment switch
    {
        UIAlign.Center => free / 2f,
        UIAlign.End => free,
        _ => 0f,
    };
}
