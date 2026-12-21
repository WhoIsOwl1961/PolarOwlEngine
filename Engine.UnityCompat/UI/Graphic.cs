using System;
using Engine.Graphics;
using UnityEngine.EventSystems;
using EngineColor = Engine.Graphics.Color;
using EngineTexture = Engine.Graphics.Texture;
using Matrix = System.Numerics.Matrix3x2;
using NVector2 = System.Numerics.Vector2;

namespace UnityEngine.UI;

/// <summary>Масштаб холста под разные экраны.</summary>
[RequireComponent(typeof(Canvas))]
public class CanvasScaler : UIBehaviour
{
    public enum ScaleMode
    {
        ConstantPixelSize = 0,
        ScaleWithScreenSize = 1,
        ConstantPhysicalSize = 2,
    }

    public enum ScreenMatchMode
    {
        MatchWidthOrHeight = 0,
        Expand = 1,
        Shrink = 2,
    }

    public ScaleMode uiScaleMode { get; set; } = ScaleMode.ConstantPixelSize;

    public float scaleFactor { get; set; } = 1f;

    /// <summary>Разрешение, под которое рисовали интерфейс (для ScaleWithScreenSize).</summary>
    public Vector2 referenceResolution { get; set; } = new(800f, 600f);

    public ScreenMatchMode screenMatchMode { get; set; } = ScreenMatchMode.MatchWidthOrHeight;

    /// <summary>0 — подгонять по ширине, 1 — по высоте.</summary>
    public float matchWidthOrHeight { get; set; }

    public float referencePixelsPerUnit { get; set; } = 100f;

    public float dynamicPixelsPerUnit { get; set; } = 1f;

    internal float ComputeScaleFactor()
    {
        if (uiScaleMode != ScaleMode.ScaleWithScreenSize)
            return scaleFactor > 0f ? scaleFactor : 1f;
        var reference = referenceResolution;
        if (reference.x <= 0f || reference.y <= 0f)
            return 1f;
        float sx = Screen.width / reference.x;
        float sy = Screen.height / reference.y;
        return screenMatchMode switch
        {
            ScreenMatchMode.Expand => MathF.Min(sx, sy),
            ScreenMatchMode.Shrink => MathF.Max(sx, sy),
            // Как в Unity: среднее в логарифмах.
            _ => MathF.Pow(2f, Mathf.Lerp(MathF.Log2(sx), MathF.Log2(sy), Mathf.Clamp01(matchWidthOrHeight))),
        };
    }
}

/// <summary>Луч мыши по холсту (здесь холсты ловят мышь сами — компонент для совместимости).</summary>
[RequireComponent(typeof(Canvas))]
public class GraphicRaycaster : UIBehaviour
{
    public bool ignoreReversedGraphics { get; set; } = true;
}

/// <summary>
/// Основа видимых элементов интерфейса: цвет, raycastTarget (ловит ли мышь), плавная смена цвета.
/// </summary>
[RequireComponent(typeof(RectTransform))]
[RequireComponent(typeof(CanvasRenderer))]
public abstract class Graphic : UIBehaviour
{
    [NonSerialized] private Color _tintFrom = Color.white;
    [NonSerialized] private Color _tintTo = Color.white;
    [NonSerialized] private float _tintStart;
    [NonSerialized] private float _tintDuration;
    [NonSerialized] private bool _tintRealtime;
    private Color _color = Color.white;

    /// <summary>Цвет элемента (умножается на текстуру).</summary>
    public virtual Color color
    {
        get => _color;
        set => _color = value;
    }

    /// <summary>Ловит ли элемент мышь (клики проходят «сквозь» элементы с false).</summary>
    public virtual bool raycastTarget { get; set; } = true;

    public Vector4 raycastPadding { get; set; }

    public RectTransform rectTransform => gameObject.EnsureRectTransform();

    public CanvasRenderer canvasRenderer => GetComponent<CanvasRenderer>() ?? gameObject.AddComponent<CanvasRenderer>();

    /// <summary>Ближайший Canvas выше по иерархии.</summary>
    public Canvas canvas => GetComponentInParent<Canvas>(true);

    public int depth => -1;

    public static Material defaultGraphicMaterial => null;

    public virtual Material material { get; set; }

    /// <summary>Плавно перекрасить (цвет умножается на color) за duration секунд.</summary>
    public virtual void CrossFadeColor(Color targetColor, float duration, bool ignoreTimeScale, bool useAlpha) =>
        CrossFadeColor(targetColor, duration, ignoreTimeScale, useAlpha, true);

    public virtual void CrossFadeColor(Color targetColor, float duration, bool ignoreTimeScale, bool useAlpha, bool useRGB)
    {
        Color current = CurrentTint;
        Color target = targetColor;
        if (!useRGB)
        {
            target.r = current.r;
            target.g = current.g;
            target.b = current.b;
        }
        if (!useAlpha)
            target.a = current.a;
        _tintFrom = current;
        _tintTo = target;
        _tintRealtime = ignoreTimeScale;
        _tintStart = Now;
        _tintDuration = MathF.Max(0f, duration);
    }

    /// <summary>Плавно сменить прозрачность.</summary>
    public virtual void CrossFadeAlpha(float alpha, float duration, bool ignoreTimeScale) =>
        CrossFadeColor(new Color(1f, 1f, 1f, alpha), duration, ignoreTimeScale, true, false);

    public virtual void SetAllDirty()
    {
    }

    public virtual void SetVerticesDirty()
    {
    }

    public virtual void SetLayoutDirty()
    {
    }

    public virtual void SetMaterialDirty()
    {
    }

    public virtual void SetNativeSize()
    {
    }

    /// <summary>Предпочтительный размер (для раскладок).</summary>
    internal virtual Vector2 PreferredSize(float widthLimit) => rectTransform.rect.size;

    private float Now => _tintRealtime ? Time.realtimeSinceStartup : Time.time;

    private Color CurrentTint
    {
        get
        {
            if (_tintDuration <= 0f)
                return _tintTo;
            float t = Mathf.Clamp01((Now - _tintStart) / _tintDuration);
            return Color.Lerp(_tintFrom, _tintTo, t);
        }
    }

    /// <summary>Итоговый цвет: color × оттенок перехода × CanvasRenderer × прозрачность групп.</summary>
    internal EngineColor FinalColor(float groupAlpha)
    {
        Color result = _color * CurrentTint;
        if (GetComponent<CanvasRenderer>() is { } renderer)
            result *= renderer.Tint;
        result.a *= groupAlpha;
        return result;
    }

    /// <summary>Нарисовать: matrix — «свои координаты → цель холста».</summary>
    internal abstract void Draw(SpriteBatch batch, Matrix matrix, float groupAlpha);

    /// <summary>Попадание точки (в своих координатах).</summary>
    internal virtual bool Raycast(Vector2 local)
    {
        Rect r = rectTransform.rect;
        var padding = raycastPadding;
        return local.x >= r.xMin + padding.x && local.x <= r.xMax - padding.z
            && local.y >= r.yMin + padding.y && local.y <= r.yMax - padding.w;
    }
}

/// <summary>Отрисовка прямоугольников интерфейса с любой матрицей (поворот, масштаб, отражение).</summary>
internal static class UIDraw
{
    /// <summary>Кусок текстуры src в прямоугольник (left, top, width, height) своих координат (Y вверх).</summary>
    public static void Quad(SpriteBatch batch, EngineTexture texture, Engine.RectInt src, Matrix matrix,
        float left, float top, float width, float height, EngineColor color)
    {
        if (src.Width <= 0 || src.Height <= 0 || width <= 0f || height <= 0f)
            return;
        var corner = NVector2.Transform(new NVector2(left, top), matrix);
        var side = NVector2.TransformNormal(new NVector2(width, 0f), matrix);
        var down = NVector2.TransformNormal(new NVector2(0f, -height), matrix);
        float rotation = MathF.Atan2(side.Y, side.X);
        var downAxis = new NVector2(-MathF.Sin(rotation), MathF.Cos(rotation));
        var scale = new NVector2(side.Length() / src.Width, NVector2.Dot(down, downAxis) / src.Height);
        batch.Draw(texture, corner, src, color, rotation, NVector2.Zero, scale);
    }

    /// <summary>9-slice: border — рамка в пикселях кадра (слева, снизу, справа, сверху), unitsPerPixel — размер пикселя рамки на холсте.</summary>
    public static void NineSlice(SpriteBatch batch, EngineTexture texture, Engine.RectInt source, Vector4 border, float unitsPerPixel,
        Rect rect, Matrix matrix, EngineColor color, bool fillCenter)
    {
        int left = Math.Clamp((int)MathF.Round(border.x), 0, source.Width);
        int right = Math.Clamp((int)MathF.Round(border.z), 0, source.Width - left);
        int bottom = Math.Clamp((int)MathF.Round(border.y), 0, source.Height);
        int top = Math.Clamp((int)MathF.Round(border.w), 0, source.Height - bottom);

        float l = left * unitsPerPixel, r = right * unitsPerPixel, b = bottom * unitsPerPixel, t = top * unitsPerPixel;
        if (l + r > rect.width && l + r > 0f)
        {
            float k = rect.width / (l + r);
            l *= k;
            r *= k;
        }
        if (b + t > rect.height && b + t > 0f)
        {
            float k = rect.height / (b + t);
            b *= k;
            t *= k;
        }

        Span<float> x = stackalloc float[] { rect.xMin, rect.xMin + l, rect.xMax - r };
        Span<float> w = stackalloc float[] { l, rect.width - l - r, r };
        Span<int> sx = stackalloc int[] { source.X, source.X + left, source.Right - right };
        Span<int> sw = stackalloc int[] { left, source.Width - left - right, right };
        Span<float> y = stackalloc float[] { rect.yMax, rect.yMax - t, rect.yMin + b };
        Span<float> h = stackalloc float[] { t, rect.height - t - b, b };
        Span<int> sy = stackalloc int[] { source.Y, source.Y + top, source.Bottom - bottom };
        Span<int> sh = stackalloc int[] { top, source.Height - top - bottom, bottom };

        for (int row = 0; row < 3; row++)
        {
            for (int column = 0; column < 3; column++)
            {
                if (row == 1 && column == 1 && !fillCenter)
                    continue;
                Quad(batch, texture, new Engine.RectInt(sx[column], sy[row], sw[column], sh[row]), matrix,
                    x[column], y[row], w[column], h[row], color);
            }
        }
    }
}
