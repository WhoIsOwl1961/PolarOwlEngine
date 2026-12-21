using System;

namespace UnityEngine;

/// <summary>Как строится сетка спрайта (здесь всегда прямоугольник).</summary>
public enum SpriteMeshType
{
    FullRect = 0,
    Tight = 1,
}

/// <summary>
/// Спрайт как в Unity: кусок текстуры (кадр атласа), точка привязки, пикселей на единицу
/// и рамка для 9-slice. Создаётся через Sprite.Create(...) или Resources.Load&lt;Sprite&gt;(...).
/// rect и pivot — в пикселях текстуры, отсчёт снизу слева (как в Unity).
/// </summary>
public sealed class Sprite : Object
{
    private Sprite(Texture2D texture, Rect rect, Vector2 pivot, float pixelsPerUnit, Vector4 border)
    {
        this.texture = texture;
        this.rect = rect;
        this.pivot = pivot;
        this.pixelsPerUnit = pixelsPerUnit;
        this.border = border;
        name = texture.name;
    }

    /// <summary>Текстура (атлас), из которой вырезан спрайт.</summary>
    public Texture2D texture { get; }

    /// <summary>Кадр в текстуре, пиксели, (0,0) — левый нижний угол текстуры.</summary>
    public Rect rect { get; }

    public Rect textureRect => rect;

    public Vector2 textureRectOffset => Vector2.zero;

    /// <summary>Точка привязки в пикселях от левого нижнего угла кадра.</summary>
    public Vector2 pivot { get; }

    public float pixelsPerUnit { get; }

    /// <summary>Рамка 9-slice в пикселях: x — слева, y — снизу, z — справа, w — сверху.</summary>
    public Vector4 border { get; }

    public bool packed => false;

    /// <summary>Границы спрайта в его локальных координатах (единицы Unity, центр — от pivot).</summary>
    public Bounds bounds
    {
        get
        {
            var size = new Vector2(rect.width, rect.height) / pixelsPerUnit;
            var center = (new Vector2(rect.width, rect.height) * 0.5f - pivot) / pixelsPerUnit;
            return new Bounds(center, new Vector3(size.x, size.y, 0f));
        }
    }

    /// <summary>Кадр в координатах текстуры движка (сверху вниз).</summary>
    internal Engine.RectInt Source
    {
        get
        {
            int x = (int)MathF.Round(rect.x);
            int width = (int)MathF.Round(rect.width);
            int height = (int)MathF.Round(rect.height);
            int y = texture.height - (int)MathF.Round(rect.y) - height;
            return new Engine.RectInt(x, y, width, height);
        }
    }

    /// <summary>
    /// Создать спрайт. pivot — нормированный (0..1 от размера rect): (0.5, 0.5) — центр, (0, 0) — левый нижний угол.
    /// border — рамка для 9-slice в пикселях (слева, снизу, справа, сверху).
    /// </summary>
    public static Sprite Create(Texture2D texture, Rect rect, Vector2 pivot, float pixelsPerUnit = 100f, uint extrude = 0,
        SpriteMeshType meshType = SpriteMeshType.Tight, Vector4 border = default, bool generateFallbackPhysicsShape = false)
    {
        if (texture is null)
        {
            Debug.LogError("Sprite.Create: texture is null.");
            return null;
        }
        if (rect.width <= 0f || rect.height <= 0f || rect.xMin < 0f || rect.yMin < 0f
            || rect.xMax > texture.width + 0.001f || rect.yMax > texture.height + 0.001f)
        {
            Debug.LogError($"Sprite.Create: rect {rect} выходит за текстуру {texture.width}×{texture.height}.");
            return null;
        }
        if (pixelsPerUnit <= 0f)
            pixelsPerUnit = 100f;
        var pivotPixels = new Vector2(pivot.x * rect.width, pivot.y * rect.height);
        return new Sprite(texture, rect, pivotPixels, pixelsPerUnit, border);
    }

    public static Sprite Create(Texture2D texture, Rect rect, Vector2 pivot, float pixelsPerUnit, uint extrude, SpriteMeshType meshType) =>
        Create(texture, rect, pivot, pixelsPerUnit, extrude, meshType, Vector4.zero);

    public static Sprite Create(Texture2D texture, Rect rect, Vector2 pivot, float pixelsPerUnit, uint extrude) =>
        Create(texture, rect, pivot, pixelsPerUnit, extrude, SpriteMeshType.Tight, Vector4.zero);

    public static Sprite Create(Texture2D texture, Rect rect, Vector2 pivot, float pixelsPerUnit) =>
        Create(texture, rect, pivot, pixelsPerUnit, 0, SpriteMeshType.Tight, Vector4.zero);

    public static Sprite Create(Texture2D texture, Rect rect, Vector2 pivot) =>
        Create(texture, rect, pivot, 100f, 0, SpriteMeshType.Tight, Vector4.zero);
}
