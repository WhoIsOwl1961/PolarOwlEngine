using System;
using System.Collections.Generic;
using UnityEngine.EventSystems;

namespace UnityEngine.UI;

/// <summary>
/// Основа раскладок: дети расставляются сами (каждый кадр перед отрисовкой).
/// Поддержано упрощённо: padding, spacing, childAlignment, childControlWidth/Height (размер из LayoutElement
/// или «естественный» размер текста/картинки), childForceExpandWidth/Height (растянуть по свободному месту).
/// </summary>
[RequireComponent(typeof(RectTransform))]
public abstract class LayoutGroup : UIBehaviour
{
    public RectOffset padding { get; set; } = new();

    public TextAnchor childAlignment { get; set; } = TextAnchor.UpperLeft;

    public RectTransform rectTransform => gameObject.EnsureRectTransform();

    /// <summary>Размер содержимого (для ContentSizeFitter).</summary>
    internal abstract Vector2 PreferredSize();

    /// <summary>Расставить детей.</summary>
    internal abstract void Arrange();

    /// <summary>Дети, участвующие в раскладке (активные, без LayoutElement.ignoreLayout).</summary>
    internal List<RectTransform> LayoutChildren()
    {
        var result = new List<RectTransform>();
        foreach (Transform child in rectTransform)
        {
            if (child is not RectTransform rect || !child.gameObject.activeSelf)
                continue;
            if (child.gameObject.GetComponent<LayoutElement>() is { ignoreLayout: true } element && element.enabled)
                continue;
            result.Add(rect);
        }
        return result;
    }

    /// <summary>Предпочтительный размер ребёнка: LayoutElement, иначе естественный размер, иначе текущий.</summary>
    internal static Vector2 ChildSize(RectTransform child, bool controlWidth, bool controlHeight, float widthLimit)
    {
        Vector2 current = child.rect.size;
        if (!controlWidth && !controlHeight)
            return current;
        Vector2 natural = UISystem.PreferredSize(child, widthLimit);
        var element = child.gameObject.GetComponent<LayoutElement>();
        float width = current.x, height = current.y;
        if (controlWidth)
        {
            width = element is { preferredWidth: >= 0f } ? element.preferredWidth : natural.x;
            if (element is { minWidth: >= 0f })
                width = MathF.Max(width, element.minWidth);
        }
        if (controlHeight)
        {
            height = element is { preferredHeight: >= 0f } ? element.preferredHeight : natural.y;
            if (element is { minHeight: >= 0f })
                height = MathF.Max(height, element.minHeight);
        }
        return new Vector2(width, height);
    }

    /// <summary>Поставить ребёнка: левый верхний угол (x, top) в координатах родителя, размер (w, h).</summary>
    internal void Place(RectTransform child, float x, float top, float width, float height)
    {
        Rect parentRect = rectTransform.rect;
        child.anchorMin = new Vector2(0f, 1f);
        child.anchorMax = new Vector2(0f, 1f);
        child.sizeDelta = new Vector2(width, height);
        Vector2 pivot = child.pivot;
        var pivotPosition = new Vector2(x + pivot.x * width, top - (1f - pivot.y) * height);
        var anchor = new Vector2(parentRect.xMin, parentRect.yMax);
        child.anchoredPosition = pivotPosition - anchor;
    }

    /// <summary>Сдвиг по выравниванию: 0 — начало, 0.5 — середина, 1 — конец.</summary>
    internal float AlignX => (int)childAlignment % 3 * 0.5f;

    internal float AlignY => (int)childAlignment / 3 * 0.5f;
}

/// <summary>Общее для горизонтальной и вертикальной раскладки.</summary>
public abstract class HorizontalOrVerticalLayoutGroup : LayoutGroup
{
    public float spacing { get; set; }

    public bool childForceExpandWidth { get; set; } = true;

    public bool childForceExpandHeight { get; set; } = true;

    public bool childControlWidth { get; set; }

    public bool childControlHeight { get; set; }

    public bool childScaleWidth { get; set; }

    public bool childScaleHeight { get; set; }

    public bool reverseArrangement { get; set; }

    internal abstract bool IsVertical { get; }

    internal override Vector2 PreferredSize()
    {
        var children = LayoutChildren();
        float main = 0f, cross = 0f;
        int axis = IsVertical ? 1 : 0;
        float crossLimit = IsVertical ? rectTransform.rect.width - padding.horizontal : -1f;
        foreach (var child in children)
        {
            Vector2 size = ChildSize(child, childControlWidth, childControlHeight, crossLimit);
            main += size[axis];
            cross = MathF.Max(cross, size[1 - axis]);
        }
        if (children.Count > 1)
            main += spacing * (children.Count - 1);
        return IsVertical
            ? new Vector2(cross + padding.horizontal, main + padding.vertical)
            : new Vector2(main + padding.horizontal, cross + padding.vertical);
    }

    internal override void Arrange()
    {
        var children = LayoutChildren();
        if (children.Count == 0)
            return;
        if (reverseArrangement)
            children.Reverse();
        Rect rect = rectTransform.rect;
        float innerWidth = rect.width - padding.horizontal;
        float innerHeight = rect.height - padding.vertical;
        bool vertical = IsVertical;

        var sizes = new Vector2[children.Count];
        float total = spacing * (children.Count - 1);
        for (int i = 0; i < children.Count; i++)
        {
            sizes[i] = ChildSize(children[i], childControlWidth, childControlHeight, vertical ? innerWidth : -1f);
            // Поперёк — растянуть на всю ширину/высоту, если раскладка управляет этим размером.
            if (vertical && childControlWidth && childForceExpandWidth)
                sizes[i].x = innerWidth;
            if (!vertical && childControlHeight && childForceExpandHeight)
                sizes[i].y = innerHeight;
            total += vertical ? sizes[i].y : sizes[i].x;
        }

        // Вдоль — свободное место поровну (размер растёт, если им управляет раскладка; иначе растут промежутки).
        float free = (vertical ? innerHeight : innerWidth) - total;
        bool expand = vertical ? childForceExpandHeight : childForceExpandWidth;
        bool control = vertical ? childControlHeight : childControlWidth;
        float extraSize = 0f, extraGap = 0f;
        if (expand && free > 0f)
        {
            if (control)
                extraSize = free / children.Count;
            else
                extraGap = free / children.Count;
            total += free;
            free = 0f;
        }

        if (vertical)
        {
            float y = rect.yMax - padding.top - MathF.Max(0f, free) * AlignY;
            for (int i = 0; i < children.Count; i++)
            {
                float h = sizes[i].y + extraSize;
                float w = sizes[i].x;
                float x = rect.xMin + padding.left + (innerWidth - w) * AlignX;
                Place(children[i], x, y - extraGap / 2f, w, h);
                y -= h + extraGap + spacing;
            }
        }
        else
        {
            float x = rect.xMin + padding.left + MathF.Max(0f, free) * AlignX;
            for (int i = 0; i < children.Count; i++)
            {
                float w = sizes[i].x + extraSize;
                float h = sizes[i].y;
                float top = rect.yMax - padding.top - (innerHeight - h) * AlignY;
                Place(children[i], x + extraGap / 2f, top, w, h);
                x += w + extraGap + spacing;
            }
        }
    }
}

/// <summary>Дети в столбик сверху вниз.</summary>
public class VerticalLayoutGroup : HorizontalOrVerticalLayoutGroup
{
    internal override bool IsVertical => true;
}

/// <summary>Дети в ряд слева направо.</summary>
public class HorizontalLayoutGroup : HorizontalOrVerticalLayoutGroup
{
    internal override bool IsVertical => false;
}

/// <summary>Сетка ячеек cellSize слева направо, сверху вниз.</summary>
public class GridLayoutGroup : LayoutGroup
{
    public enum Corner
    {
        UpperLeft = 0,
        UpperRight = 1,
        LowerLeft = 2,
        LowerRight = 3,
    }

    public enum Axis
    {
        Horizontal = 0,
        Vertical = 1,
    }

    public enum Constraint
    {
        Flexible = 0,
        FixedColumnCount = 1,
        FixedRowCount = 2,
    }

    public Vector2 cellSize { get; set; } = new(100f, 100f);

    public Vector2 spacing { get; set; }

    public Corner startCorner { get; set; } = Corner.UpperLeft;

    public Axis startAxis { get; set; } = Axis.Horizontal;

    public Constraint constraint { get; set; } = Constraint.Flexible;

    public int constraintCount { get; set; } = 2;

    private int Columns(int count)
    {
        switch (constraint)
        {
            case Constraint.FixedColumnCount:
                return Math.Max(1, constraintCount);
            case Constraint.FixedRowCount:
                return Math.Max(1, (count + Math.Max(1, constraintCount) - 1) / Math.Max(1, constraintCount));
            default:
                float inner = rectTransform.rect.width - padding.horizontal;
                return Math.Max(1, (int)((inner + spacing.x + 0.001f) / (cellSize.x + spacing.x)));
        }
    }

    internal override Vector2 PreferredSize()
    {
        int count = LayoutChildren().Count;
        int columns = Math.Min(Columns(count), Math.Max(1, count));
        int rows = count == 0 ? 0 : (count + columns - 1) / columns;
        return new Vector2(
            padding.horizontal + columns * cellSize.x + Math.Max(0, columns - 1) * spacing.x,
            padding.vertical + rows * cellSize.y + Math.Max(0, rows - 1) * spacing.y);
    }

    internal override void Arrange()
    {
        var children = LayoutChildren();
        if (children.Count == 0)
            return;
        Rect rect = rectTransform.rect;
        int columns = Columns(children.Count);
        int rows = (children.Count + columns - 1) / columns;
        int usedColumns = Math.Min(columns, children.Count);
        float contentWidth = usedColumns * cellSize.x + (usedColumns - 1) * spacing.x;
        float contentHeight = rows * cellSize.y + (rows - 1) * spacing.y;
        float innerWidth = rect.width - padding.horizontal;
        float innerHeight = rect.height - padding.vertical;
        float startX = rect.xMin + padding.left + (innerWidth - contentWidth) * AlignX;
        float startTop = rect.yMax - padding.top - (innerHeight - contentHeight) * AlignY;
        bool right = startCorner is Corner.UpperRight or Corner.LowerRight;
        bool bottom = startCorner is Corner.LowerLeft or Corner.LowerRight;

        for (int i = 0; i < children.Count; i++)
        {
            int column, row;
            if (startAxis == Axis.Horizontal)
            {
                column = i % columns;
                row = i / columns;
            }
            else
            {
                row = i % rows;
                column = i / rows;
            }
            if (right)
                column = usedColumns - 1 - column;
            if (bottom)
                row = rows - 1 - row;
            Place(children[i], startX + column * (cellSize.x + spacing.x), startTop - row * (cellSize.y + spacing.y),
                cellSize.x, cellSize.y);
        }
    }
}

/// <summary>Свои размеры элемента для раскладок (-1 — не задано).</summary>
public class LayoutElement : UIBehaviour
{
    public bool ignoreLayout { get; set; }

    public float minWidth { get; set; } = -1f;

    public float minHeight { get; set; } = -1f;

    public float preferredWidth { get; set; } = -1f;

    public float preferredHeight { get; set; } = -1f;

    public float flexibleWidth { get; set; } = -1f;

    public float flexibleHeight { get; set; } = -1f;

    public int layoutPriority { get; set; } = 1;
}

/// <summary>Подгоняет размер под содержимое (текст или раскладку детей).</summary>
[RequireComponent(typeof(RectTransform))]
public class ContentSizeFitter : UIBehaviour
{
    public enum FitMode
    {
        Unconstrained = 0,
        MinSize = 1,
        PreferredSize = 2,
    }

    public FitMode horizontalFit { get; set; } = FitMode.Unconstrained;

    public FitMode verticalFit { get; set; } = FitMode.Unconstrained;

    internal void Fit()
    {
        var rect = gameObject.EnsureRectTransform();
        if (horizontalFit != FitMode.Unconstrained)
            rect.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, UISystem.PreferredSize(rect, -1f).x);
        if (verticalFit != FitMode.Unconstrained)
            rect.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, UISystem.PreferredSize(rect, rect.rect.width).y);
    }
}

/// <summary>Сохранить пропорции прямоугольника.</summary>
[RequireComponent(typeof(RectTransform))]
public class AspectRatioFitter : UIBehaviour
{
    public enum AspectMode
    {
        None = 0,
        WidthControlsHeight = 1,
        HeightControlsWidth = 2,
        FitInParent = 3,
        EnvelopeParent = 4,
    }

    public AspectMode aspectMode { get; set; }

    public float aspectRatio { get; set; } = 1f;
}

/// <summary>Пересчёт раскладок из кода.</summary>
public static class LayoutRebuilder
{
    public static void ForceRebuildLayoutImmediate(RectTransform layoutRoot)
    {
        if (layoutRoot is not null)
            UISystem.ApplyLayout(layoutRoot);
    }

    public static void MarkLayoutForRebuild(RectTransform rect)
    {
    }
}
