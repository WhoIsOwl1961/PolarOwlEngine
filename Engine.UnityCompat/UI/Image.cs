using System;
using Engine.Graphics;
using EngineColor = Engine.Graphics.Color;
using Matrix = System.Numerics.Matrix3x2;

namespace UnityEngine.UI;

/// <summary>
/// Картинка интерфейса: sprite (или белый прямоугольник без спрайта), color, type
/// (Simple, Sliced — 9-slice по рамке спрайта, Filled — заполнение fillAmount), preserveAspect.
/// </summary>
public class Image : MaskableGraphic
{
    public enum Type
    {
        Simple = 0,
        Sliced = 1,
        Tiled = 2,
        Filled = 3,
    }

    public enum FillMethod
    {
        Horizontal = 0,
        Vertical = 1,
        Radial90 = 2,
        Radial180 = 3,
        Radial360 = 4,
    }

    public enum OriginHorizontal
    {
        Left = 0,
        Right = 1,
    }

    public enum OriginVertical
    {
        Bottom = 0,
        Top = 1,
    }

    private float _fillAmount = 1f;

    public Sprite sprite { get; set; }

    public Sprite overrideSprite
    {
        get => sprite;
        set => sprite = value;
    }

    public Type type { get; set; } = Type.Simple;

    public bool preserveAspect { get; set; }

    public bool fillCenter { get; set; } = true;

    /// <summary>Заполнение 0..1 (для type = Filled). Радиальные способы рисуются упрощённо — как вертикальное заполнение.</summary>
    public float fillAmount
    {
        get => _fillAmount;
        set => _fillAmount = Mathf.Clamp01(value);
    }

    public FillMethod fillMethod { get; set; } = FillMethod.Radial360;

    /// <summary>Откуда заполнять: для Horizontal 0 — слева, 1 — справа; для Vertical 0 — снизу, 1 — сверху.</summary>
    public int fillOrigin { get; set; }

    public bool fillClockwise { get; set; } = true;

    public float pixelsPerUnitMultiplier { get; set; } = 1f;

    public bool useSpriteMesh { get; set; }

    public float alphaHitTestMinimumThreshold { get; set; }

    public bool hasBorder => sprite is { } s && s.border.sqrMagnitude > 0f;

    /// <summary>Пикселей спрайта на единицу холста.</summary>
    public float pixelsPerUnit
    {
        get
        {
            float reference = canvas?.referencePixelsPerUnit ?? 100f;
            float spritePpu = sprite?.pixelsPerUnit ?? 100f;
            return spritePpu / reference * MathF.Max(0.0001f, pixelsPerUnitMultiplier);
        }
    }

    /// <summary>Размер как у спрайта (в пикселях кадра).</summary>
    public override void SetNativeSize()
    {
        if (sprite is null)
            return;
        var size = new Vector2(sprite.rect.width, sprite.rect.height) / pixelsPerUnit;
        rectTransform.anchorMax = rectTransform.anchorMin;
        rectTransform.sizeDelta = size;
    }

    internal override Vector2 PreferredSize(float widthLimit) =>
        sprite is null ? Vector2.zero : new Vector2(sprite.rect.width, sprite.rect.height) / pixelsPerUnit;

    internal override void Draw(SpriteBatch batch, Matrix matrix, float groupAlpha)
    {
        EngineColor color = FinalColor(groupAlpha);
        if (color.A <= 0f)
            return;
        Rect rect = rectTransform.rect;
        var current = sprite;
        if (current?.texture?.NativeTexture is not { } texture)
        {
            UIDraw.Quad(batch, batch.Pixel, new Engine.RectInt(0, 0, 1, 1), matrix, rect.xMin, rect.yMax, rect.width, rect.height, color);
            return;
        }
        var source = current.Source;

        switch (type)
        {
            case Type.Sliced or Type.Tiled when hasBorder:
                UIDraw.NineSlice(batch, texture, source, current.border, 1f / pixelsPerUnit, rect, matrix, color, fillCenter);
                return;
            case Type.Filled:
                DrawFilled(batch, texture, source, rect, matrix, color);
                return;
        }

        if (preserveAspect)
            rect = FitAspect(rect, current.rect.width / current.rect.height);
        UIDraw.Quad(batch, texture, source, matrix, rect.xMin, rect.yMax, rect.width, rect.height, color);
    }

    private void DrawFilled(SpriteBatch batch, Engine.Graphics.Texture texture, Engine.RectInt source, Rect rect, Matrix matrix, EngineColor color)
    {
        float amount = _fillAmount;
        if (amount <= 0f)
            return;
        if (preserveAspect && sprite is not null)
            rect = FitAspect(rect, sprite.rect.width / sprite.rect.height);

        if (fillMethod == FillMethod.Horizontal)
        {
            float width = rect.width * amount;
            int sourceWidth = Math.Max(1, (int)MathF.Round(source.Width * amount));
            bool fromRight = fillOrigin == (int)OriginHorizontal.Right;
            float left = fromRight ? rect.xMax - width : rect.xMin;
            int sourceX = fromRight ? source.Right - sourceWidth : source.X;
            UIDraw.Quad(batch, texture, new Engine.RectInt(sourceX, source.Y, sourceWidth, source.Height), matrix,
                left, rect.yMax, width, rect.height, color);
            return;
        }

        // Vertical (и упрощённо радиальные): снизу вверх или сверху вниз.
        float height = rect.height * amount;
        int sourceHeight = Math.Max(1, (int)MathF.Round(source.Height * amount));
        bool fromTop = fillMethod == FillMethod.Vertical && fillOrigin == (int)OriginVertical.Top;
        float top = fromTop ? rect.yMax : rect.yMin + height;
        int sourceY = fromTop ? source.Y : source.Bottom - sourceHeight;
        UIDraw.Quad(batch, texture, new Engine.RectInt(source.X, sourceY, source.Width, sourceHeight), matrix,
            rect.xMin, top, rect.width, height, color);
    }

    private static Rect FitAspect(Rect rect, float aspect)
    {
        if (aspect <= 0f || rect.height <= 0f)
            return rect;
        float rectAspect = rect.width / rect.height;
        if (rectAspect > aspect)
        {
            float width = rect.height * aspect;
            return new Rect(rect.center.x - width / 2f, rect.yMin, width, rect.height);
        }
        float height = rect.width / aspect;
        return new Rect(rect.xMin, rect.center.y - height / 2f, rect.width, height);
    }
}

/// <summary>Текстура целиком (или кусок по uvRect) без спрайта.</summary>
public class RawImage : MaskableGraphic
{
    public Texture texture { get; set; }

    /// <summary>Кусок текстуры в долях (0..1), (0,0) — левый нижний угол.</summary>
    public Rect uvRect { get; set; } = new(0f, 0f, 1f, 1f);

    public Texture mainTexture => texture;

    public override void SetNativeSize()
    {
        if (texture is null)
            return;
        rectTransform.anchorMax = rectTransform.anchorMin;
        rectTransform.sizeDelta = new Vector2(texture.width * uvRect.width, texture.height * uvRect.height);
    }

    internal override void Draw(SpriteBatch batch, Matrix matrix, float groupAlpha)
    {
        EngineColor color = FinalColor(groupAlpha);
        if (color.A <= 0f)
            return;
        Rect rect = rectTransform.rect;
        if ((texture as Texture2D)?.NativeTexture is not { } native)
        {
            UIDraw.Quad(batch, batch.Pixel, new Engine.RectInt(0, 0, 1, 1), matrix, rect.xMin, rect.yMax, rect.width, rect.height, color);
            return;
        }
        var uv = uvRect;
        var source = new Engine.RectInt(
            (int)MathF.Round(uv.x * native.Width),
            (int)MathF.Round((1f - uv.y - uv.height) * native.Height),
            Math.Max(1, (int)MathF.Round(uv.width * native.Width)),
            Math.Max(1, (int)MathF.Round(uv.height * native.Height)));
        UIDraw.Quad(batch, native, source, matrix, rect.xMin, rect.yMax, rect.width, rect.height, color);
    }
}

/// <summary>Элемент, который можно обрезать маской (маски здесь не обрезают — только для совместимости).</summary>
public abstract class MaskableGraphic : Graphic
{
    public bool maskable { get; set; } = true;
}

/// <summary>Маска (здесь не обрезает детей — только для совместимости).</summary>
public class Mask : EventSystems.UIBehaviour
{
    public bool showMaskGraphic { get; set; } = true;
}

/// <summary>Обрезка прямоугольником (здесь не обрезает — только для совместимости).</summary>
public class RectMask2D : EventSystems.UIBehaviour
{
    public Vector4 padding { get; set; }
}
