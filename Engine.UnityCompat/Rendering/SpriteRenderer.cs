using System;
using System.Collections.Generic;
using Engine.Graphics;
using Engine.Scenes;
using Engine.Serialization;
using EngineColor = Engine.Graphics.Color;
using EngineTexture = Engine.Graphics.Texture;
using NVector2 = System.Numerics.Vector2;

namespace UnityEngine;

/// <summary>Как рисовать спрайт.</summary>
public enum SpriteDrawMode
{
    /// <summary>Как есть: размер спрайта = кадр / pixelsPerUnit.</summary>
    Simple = 0,

    /// <summary>9-slice: углы не растягиваются, края тянутся, размер — SpriteRenderer.size.</summary>
    Sliced = 1,

    /// <summary>Здесь рисуется как Sliced.</summary>
    Tiled = 2,
}

public enum SpriteTileMode
{
    Continuous = 0,
    Adaptive = 1,
}

public enum SpriteMaskInteraction
{
    None = 0,
    VisibleInsideMask = 1,
    VisibleOutsideMask = 2,
}

/// <summary>
/// Основа рисующих компонентов. Порядок отрисовки: sortingOrder (меньше — ниже),
/// при равном — по z (дальше от камеры, то есть больше z, — ниже).
/// </summary>
public abstract class Renderer : Component, IRenderable
{
    [DontSave]
    public bool enabled
    {
        get => Enabled;
        set => Enabled = value;
    }

    /// <summary>Порядок внутри слоя: больше — выше.</summary>
    public int sortingOrder { get; set; }

    /// <summary>Слой сортировки (здесь только хранится: порядок задаёт sortingOrder).</summary>
    public string sortingLayerName { get; set; } = "Default";

    public int sortingLayerID { get; set; }

    public bool forceRenderingOff { get; set; }

    /// <summary>Рисуется ли (включён и объект активен).</summary>
    public bool isVisible => IsAlive && Enabled && Owner.IsActiveInHierarchy && !forceRenderingOff;

    /// <summary>Границы в мире (единицы Unity).</summary>
    public virtual Bounds bounds => new(transform?.position ?? Vector3.zero, Vector3.zero);

    int IRenderable.Layer => sortingOrder;

    float IRenderable.SortKey => Owner is null ? 0f : -(transform?.WorldZ ?? 0f);

    bool IRenderable.ScreenSpace => false;

    void IRenderable.Render(SpriteBatch sprites)
    {
        if (!forceRenderingOff)
            Render(sprites);
    }

    internal abstract void Render(SpriteBatch sprites);
}

/// <summary>
/// Рисует Sprite как в Unity: sprite, color, flipX/flipY, sortingOrder, drawMode (Simple / Sliced) и size.
/// bounds — границы в мире; по ним (точнее, по повёрнутому прямоугольнику спрайта) работает попадание мышью (OnMouseDown).
/// </summary>
public sealed class SpriteRenderer : Renderer
{
    private static readonly List<SpriteRenderer> s_all = new();

    private Sprite _sprite;
    private Vector2 _size;
    private bool _sizeSet;
    private Color _color = Color.white;

    public Sprite sprite
    {
        get => _sprite;
        set
        {
            _sprite = value;
            if (!_sizeSet && value is not null)
                _size = new Vector2(value.rect.width, value.rect.height) / value.pixelsPerUnit;
        }
    }

    /// <summary>Цвет (умножается на цвет текстуры), a — прозрачность.</summary>
    public Color color
    {
        get => _color;
        set => _color = value;
    }

    public bool flipX { get; set; }

    public bool flipY { get; set; }

    public SpriteDrawMode drawMode { get; set; } = SpriteDrawMode.Simple;

    /// <summary>Размер в единицах Unity для Sliced/Tiled (в Simple не используется).</summary>
    public Vector2 size
    {
        get => _size;
        set
        {
            _size = value;
            _sizeSet = true;
        }
    }

    public SpriteTileMode tileMode { get; set; }

    public float adaptiveModeThreshold { get; set; } = 0.5f;

    public SpriteMaskInteraction maskInteraction { get; set; }

    /// <summary>Прямоугольник спрайта в своих координатах (единицы Unity, от pivot).</summary>
    public Bounds localBounds
    {
        get
        {
            if (!TryGetLocalRect(out var min, out var rectSize))
                return default;
            var center = min + rectSize * 0.5f;
            return new Bounds(new Vector3(center.X, center.Y, 0f), new Vector3(rectSize.X, rectSize.Y, 0f));
        }
    }

    /// <summary>Границы в мире (охватывающий прямоугольник с учётом поворота и масштаба).</summary>
    public override Bounds bounds
    {
        get
        {
            var transform = NativeTransform;
            if (transform is null || !TryGetLocalRect(out var min, out var rectSize))
                return base.bounds;
            var matrix = transform.WorldMatrix;
            var a = NVector2.Transform(min, matrix);
            var b = NVector2.Transform(min + new NVector2(rectSize.X, 0f), matrix);
            var c = NVector2.Transform(min + new NVector2(0f, rectSize.Y), matrix);
            var d = NVector2.Transform(min + rectSize, matrix);
            var lo = NVector2.Min(NVector2.Min(a, b), NVector2.Min(c, d));
            var hi = NVector2.Max(NVector2.Max(a, b), NVector2.Max(c, d));
            var result = new Bounds();
            result.SetMinMax(new Vector3(lo.X, lo.Y, this.transform.WorldZ), new Vector3(hi.X, hi.Y, this.transform.WorldZ));
            return result;
        }
    }

    /// <summary>Точка мира внутри спрайта (с учётом поворота). По ней работают OnMouseDown и т. п.</summary>
    public bool OverlapPoint(Vector2 worldPoint)
    {
        var transform = NativeTransform;
        if (transform is null || !TryGetLocalRect(out var min, out var rectSize))
            return false;
        if (!System.Numerics.Matrix3x2.Invert(transform.WorldMatrix, out var inverse))
            return false;
        var local = NVector2.Transform(worldPoint, inverse);
        return local.X >= min.X && local.X <= min.X + rectSize.X && local.Y >= min.Y && local.Y <= min.Y + rectSize.Y;
    }

    protected internal override void Awake() => s_all.Add(this);

    protected internal override void OnDestroy() => s_all.Remove(this);

    internal static void ClearRegistry() => s_all.Clear();

    /// <summary>
    /// Верхний (по sortingOrder, потом по z) спрайт сцены под точкой мира — среди объектов,
    /// у которых есть скрипт с OnMouse* (вместо коллайдера Unity). Украшения без таких скриптов мышь не перекрывают.
    /// </summary>
    internal static SpriteRenderer HitTest(Scene scene, Vector2 worldPoint)
    {
        SpriteRenderer best = null;
        for (int i = 0; i < s_all.Count; i++)
        {
            var renderer = s_all[i];
            var owner = renderer.Owner;
            if (owner is null || owner.IsDestroyed || !ReferenceEquals(owner.Scene, scene) || !renderer.isVisible || renderer._sprite is null)
                continue;
            if (!HandlesMouse(owner))
                continue;
            if (!renderer.OverlapPoint(worldPoint))
                continue;
            if (best is null || IsAbove(renderer, best))
                best = renderer;
        }
        return best;
    }

    private static bool HandlesMouse(Engine.Scenes.GameObject owner)
    {
        var components = owner.Components;
        for (int i = 0; i < components.Count; i++)
        {
            if (components[i] is MonoBehaviour { HandlesMouse: true })
                return true;
        }
        return false;
    }

    private static bool IsAbove(SpriteRenderer a, SpriteRenderer b)
    {
        if (a.sortingOrder != b.sortingOrder)
            return a.sortingOrder > b.sortingOrder;
        float za = a.transform.WorldZ, zb = b.transform.WorldZ;
        return za <= zb; // ближе к камере (меньше z) — выше; при равенстве — созданный позже
    }

    /// <summary>Прямоугольник рисования в своих координатах: левый нижний угол и размер (единицы Unity).</summary>
    private bool TryGetLocalRect(out NVector2 min, out NVector2 rectSize)
    {
        var sprite = _sprite;
        if (sprite is null || sprite.pixelsPerUnit <= 0f)
        {
            min = rectSize = NVector2.Zero;
            return false;
        }
        float ppu = sprite.pixelsPerUnit;
        var pixelSize = new NVector2(sprite.rect.width, sprite.rect.height);
        if (drawMode == SpriteDrawMode.Simple)
        {
            rectSize = pixelSize / ppu;
            min = -new NVector2(sprite.pivot.x, sprite.pivot.y) / ppu;
        }
        else
        {
            rectSize = new NVector2(_size.x, _size.y);
            var pivot01 = new NVector2(sprite.pivot.x / pixelSize.X, sprite.pivot.y / pixelSize.Y);
            min = -pivot01 * rectSize;
        }
        return true;
    }

    internal override void Render(SpriteBatch sprites)
    {
        var sprite = _sprite;
        var transform = NativeTransform;
        if (sprite?.texture is null || transform is null || !sprite.IsAlive || !TryGetLocalRect(out var min, out var rectSize))
            return;
        EngineTexture texture = sprite.texture.NativeTexture;
        if (texture is null)
            return;

        NVector2 position = transform.WorldPosition;
        float rotation = transform.WorldRotation;
        NVector2 scale = transform.WorldScale;
        if (flipX)
            scale.X = -scale.X;
        if (flipY)
            scale.Y = -scale.Y;

        // Грубая проверка «виден ли» — по описанной окружности.
        float extent = MathF.Max(min.Length(), (min + rectSize).Length());
        extent = MathF.Max(extent, MathF.Max((min + new NVector2(rectSize.X, 0f)).Length(), (min + new NVector2(0f, rectSize.Y)).Length()));
        if (!sprites.IsVisible(position, extent * MathF.Max(MathF.Abs(scale.X), MathF.Abs(scale.Y))))
            return;

        EngineColor tint = _color;
        if (drawMode == SpriteDrawMode.Simple)
        {
            sprites.DrawSpritePiece(texture, sprite.Source, min.X, min.Y + rectSize.Y, rectSize.X, rectSize.Y,
                position, rotation, scale, tint);
        }
        else
        {
            sprites.DrawNineSlice(texture, sprite.Source, sprite.border, sprite.pixelsPerUnit,
                position, rotation, scale, min, rectSize, tint);
        }
    }
}
