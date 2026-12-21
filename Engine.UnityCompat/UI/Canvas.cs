using System.Collections.Generic;
using Engine.Graphics;
using Engine.Scenes;
using Engine.Serialization;
using Matrix = System.Numerics.Matrix3x2;
using NVector2 = System.Numerics.Vector2;

namespace UnityEngine;

/// <summary>Как рисуется Canvas.</summary>
public enum RenderMode
{
    /// <summary>Поверх игры в пикселях экрана (как и ScreenSpaceCamera здесь).</summary>
    ScreenSpaceOverlay = 0,

    ScreenSpaceCamera = 1,

    /// <summary>В мире Unity (полоски здоровья над врагами и т. п.).</summary>
    WorldSpace = 2,
}

/// <summary>
/// Холст интерфейса как в Unity. Корневой Canvas рисует всех детей с RectTransform: Image, Text, Button...
/// Overlay: (0,0) холста — центр экрана, размер = экран / scaleFactor (см. CanvasScaler).
/// Порядок: sortingOrder холста, внутри — порядок в иерархии (позже — выше).
/// </summary>
[RequireComponent(typeof(RectTransform))]
public sealed class Canvas : Behaviour, IRenderable
{
    private static readonly List<Canvas> s_all = new();

    private float _scaleFactor = 1f;

    public RenderMode renderMode { get; set; } = RenderMode.ScreenSpaceOverlay;

    /// <summary>Порядок холстов: больше — выше.</summary>
    public int sortingOrder { get; set; }

    public bool overrideSorting { get; set; }

    public string sortingLayerName { get; set; } = "Default";

    public int sortingLayerID { get; set; }

    public Camera worldCamera { get; set; }

    public float planeDistance { get; set; } = 100f;

    public bool pixelPerfect { get; set; }

    /// <summary>Пикселей спрайта на единицу холста (для рамок 9-slice).</summary>
    public float referencePixelsPerUnit { get; set; } = 100f;

    /// <summary>Масштаб холста (его ставит CanvasScaler).</summary>
    [DontSave]
    public float scaleFactor
    {
        get => _scaleFactor;
        set => _scaleFactor = value > 0f ? value : 1f;
    }

    /// <summary>Нет Canvas выше по иерархии.</summary>
    public bool isRootCanvas
    {
        get
        {
            for (var t = NativeTransform?.Parent; t is not null; t = t.Parent)
            {
                foreach (var component in t.GameObject.Components)
                {
                    if (component is Canvas)
                        return false;
                }
            }
            return true;
        }
    }

    public Canvas rootCanvas
    {
        get
        {
            Canvas root = this;
            for (var t = NativeTransform?.Parent; t is not null; t = t.Parent)
            {
                foreach (var component in t.GameObject.Components)
                {
                    if (component is Canvas canvas)
                        root = canvas;
                }
            }
            return root;
        }
    }

    public RectTransform rectTransform => gameObject.EnsureRectTransform();

    public Rect pixelRect => new(0f, 0f, Screen.width, Screen.height);

    /// <summary>Пересчитать раскладки всех холстов сейчас.</summary>
    public static void ForceUpdateCanvases()
    {
        foreach (var canvas in s_all.ToArray())
        {
            if (canvas.IsAlive && canvas.isRootCanvas)
                UI.UISystem.ApplyLayout(canvas.rectTransform);
        }
    }

    protected internal override void Awake()
    {
        s_all.Add(this);
        gameObject.EnsureRectTransform();
    }

    protected internal override void OnDestroy() => s_all.Remove(this);

    internal static IReadOnlyList<Canvas> All => s_all;

    internal static void ClearRegistry() => s_all.Clear();

    /// <summary>Размер корневого Overlay-холста в его единицах.</summary>
    internal Vector2 CanvasSize
    {
        get
        {
            float scale = EffectiveScale;
            return new Vector2(Screen.width / scale, Screen.height / scale);
        }
    }

    private float EffectiveScale
    {
        get
        {
            var scaler = gameObject.GetComponent<UI.CanvasScaler>();
            if (scaler is not null && scaler.isActiveAndEnabled)
                _scaleFactor = scaler.ComputeScaleFactor();
            return _scaleFactor;
        }
    }

    /// <summary>Матрица «координаты корневого RectTransform → пиксели экрана (Overlay) или мир (WorldSpace)».</summary>
    internal Matrix RootMatrix()
    {
        if (renderMode == RenderMode.WorldSpace)
            return NativeTransform.WorldMatrix;
        float scale = EffectiveScale;
        // Холст: Y вверх, (0,0) в центре → экран игры: Y вниз, (0,0) в левом верхнем углу.
        return Matrix.CreateScale(scale, -scale) * Matrix.CreateTranslation(Screen.width / 2f, Screen.height / 2f);
    }

    /// <summary>Точка цели (пиксели экрана Y вниз / мир) → координаты Unity (экран Y вверх / мир).</summary>
    internal Vector3 TargetToUnity(NVector2 target, float z) =>
        renderMode == RenderMode.WorldSpace
            ? new Vector3(target.X, target.Y, z)
            : new Vector3(target.X, Screen.height - target.Y, z);

    internal NVector2 UnityToTarget(Vector3 point) =>
        renderMode == RenderMode.WorldSpace
            ? new NVector2(point.x, point.y)
            : new NVector2(point.x, Screen.height - point.y);

    /// <summary>Точка экрана Unity (пиксели, Y вверх) → цель холста.</summary>
    internal NVector2 ScreenToTarget(Vector2 screenPoint)
    {
        if (renderMode != RenderMode.WorldSpace)
            return new NVector2(screenPoint.x, Screen.height - screenPoint.y);
        var camera = worldCamera ?? Camera.main;
        Vector3 world = camera is not null ? camera.ScreenToWorldPoint(screenPoint) : (Vector3)screenPoint;
        return new NVector2(world.x, world.y);
    }

    int IRenderable.Layer => sortingOrder;

    float IRenderable.SortKey => renderMode == RenderMode.WorldSpace ? -(transform?.WorldZ ?? 0f) : 0f;

    bool IRenderable.ScreenSpace => renderMode != RenderMode.WorldSpace;

    void IRenderable.Render(SpriteBatch sprites)
    {
        if (isRootCanvas)
            UI.UISystem.RenderCanvas(this, sprites);
    }
}

/// <summary>Группа элементов: общая прозрачность, кликабельность, блокировка мыши.</summary>
public sealed class CanvasGroup : Behaviour
{
    private float _alpha = 1f;

    public float alpha
    {
        get => _alpha;
        set => _alpha = Mathf.Clamp01(value);
    }

    public bool interactable { get; set; } = true;

    public bool blocksRaycasts { get; set; } = true;

    public bool ignoreParentGroups { get; set; }
}

/// <summary>Прозрачность рисования элемента (как CanvasRenderer в Unity: SetAlpha/GetAlpha).</summary>
public sealed class CanvasRenderer : Component
{
    private float _alpha = 1f;
    private Color _color = Color.white;

    public bool cull { get; set; }

    public void SetAlpha(float alpha) => _alpha = Mathf.Clamp01(alpha);

    public float GetAlpha() => _alpha;

    public void SetColor(Color color) => _color = color;

    public Color GetColor() => _color;

    internal Color Tint => new(_color.r, _color.g, _color.b, _color.a * _alpha);
}
