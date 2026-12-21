namespace UnityEngine;

/// <summary>Отступы: left, right, top, bottom (у раскладок — padding).</summary>
public class RectOffset
{
    public RectOffset()
    {
    }

    public RectOffset(int left, int right, int top, int bottom)
    {
        this.left = left;
        this.right = right;
        this.top = top;
        this.bottom = bottom;
    }

    public int left { get; set; }

    public int right { get; set; }

    public int top { get; set; }

    public int bottom { get; set; }

    public int horizontal => left + right;

    public int vertical => top + bottom;

    public Rect Add(Rect rect) => new(rect.x - left, rect.y - bottom, rect.width + horizontal, rect.height + vertical);

    public Rect Remove(Rect rect) => new(rect.x + left, rect.y + bottom, rect.width - horizontal, rect.height - vertical);

    public override string ToString() => $"RectOffset (l:{left} r:{right} t:{top} b:{bottom})";
}
