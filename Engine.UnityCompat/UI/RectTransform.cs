using System;
using Matrix = System.Numerics.Matrix3x2;
using NVector2 = System.Numerics.Vector2;

namespace UnityEngine;

/// <summary>
/// Прямоугольник элемента интерфейса как в Unity: якоря (anchorMin/anchorMax), pivot, anchoredPosition, sizeDelta.
/// Координаты — единицы холста (у Canvas в режиме Overlay — пиксели экрана с учётом CanvasScaler), Y вверх.
/// Появляется сам у объектов с Canvas, Image, Text, Button... (или AddComponent&lt;RectTransform&gt;()).
/// </summary>
public sealed class RectTransform : Transform
{
    public enum Edge
    {
        Left = 0,
        Right = 1,
        Top = 2,
        Bottom = 3,
    }

    public enum Axis
    {
        Horizontal = 0,
        Vertical = 1,
    }

    private Vector2 _anchorMin = new(0.5f, 0.5f);
    private Vector2 _anchorMax = new(0.5f, 0.5f);
    private Vector2 _pivot = new(0.5f, 0.5f);
    private Vector2 _anchoredPosition;
    private Vector2 _sizeDelta = new(100f, 100f);

    internal RectTransform(GameObject gameObject, Transform previous)
        : base(gameObject)
    {
        LocalZ = previous.LocalZ;
        LocalScaleZ = previous.LocalScaleZ;
        // Позиция объекта движка у элементов интерфейса не используется: всё хранится в якорях.
        _anchoredPosition = new Vector2(Native.Position.X, Native.Position.Y);
        Native.Position = NVector2.Zero;
    }

    public Vector2 anchorMin
    {
        get => _anchorMin;
        set => _anchorMin = value;
    }

    public Vector2 anchorMax
    {
        get => _anchorMax;
        set => _anchorMax = value;
    }

    /// <summary>Точка опоры в долях размера: (0.5, 0.5) — центр, (0, 1) — левый верхний угол.</summary>
    public Vector2 pivot
    {
        get => _pivot;
        set => _pivot = value;
    }

    /// <summary>Позиция pivot относительно точки якорей.</summary>
    public Vector2 anchoredPosition
    {
        get => _anchoredPosition;
        set => _anchoredPosition = value;
    }

    public Vector3 anchoredPosition3D
    {
        get => new(_anchoredPosition.x, _anchoredPosition.y, LocalZ);
        set
        {
            _anchoredPosition = new Vector2(value.x, value.y);
            LocalZ = value.z;
        }
    }

    /// <summary>Размер сверх расстояния между якорями. При совпадающих якорях — просто размер.</summary>
    public Vector2 sizeDelta
    {
        get => _sizeDelta;
        set => _sizeDelta = value;
    }

    /// <summary>Отступ левого нижнего угла от левого нижнего якоря.</summary>
    public Vector2 offsetMin
    {
        get => _anchoredPosition - Vector2.Scale(_sizeDelta, _pivot);
        set
        {
            Vector2 offset = value - offsetMin;
            _sizeDelta -= offset;
            _anchoredPosition += Vector2.Scale(offset, Vector2.one - _pivot);
        }
    }

    /// <summary>Отступ правого верхнего угла от правого верхнего якоря.</summary>
    public Vector2 offsetMax
    {
        get => _anchoredPosition + Vector2.Scale(_sizeDelta, Vector2.one - _pivot);
        set
        {
            Vector2 offset = value - offsetMax;
            _sizeDelta += offset;
            _anchoredPosition += Vector2.Scale(offset, _pivot);
        }
    }

    /// <summary>Прямоугольник в своих координатах (относительно pivot).</summary>
    public Rect rect
    {
        get
        {
            Vector2 size;
            var canvas = OwnRootCanvas;
            if (canvas is not null && canvas.renderMode != RenderMode.WorldSpace)
                size = canvas.CanvasSize;
            else if (parent is RectTransform parentRect)
                size = _sizeDelta + Vector2.Scale(parentRect.rect.size, _anchorMax - _anchorMin);
            else
                size = _sizeDelta;
            return new Rect(-_pivot.x * size.x, -_pivot.y * size.y, size.x, size.y);
        }
    }

    /// <summary>Позиция pivot относительно pivot родителя.</summary>
    public override Vector3 localPosition
    {
        get
        {
            if (parent is RectTransform parentRect && OwnRootCanvas is null)
            {
                Rect p = parentRect.rect;
                Vector2 anchor = p.min + Vector2.Scale(p.size, _anchorMin + Vector2.Scale(_anchorMax - _anchorMin, _pivot));
                Vector2 local = anchor + _anchoredPosition;
                return new Vector3(local.x, local.y, LocalZ);
            }
            return new Vector3(_anchoredPosition.x, _anchoredPosition.y, LocalZ);
        }
        set
        {
            Vector3 current = localPosition;
            _anchoredPosition += new Vector2(value.x - current.x, value.y - current.y);
            LocalZ = value.z;
        }
    }

    /// <summary>
    /// Позиция в «мире» интерфейса: у Canvas Overlay — пиксели экрана игры ((0,0) — левый нижний угол),
    /// у Canvas WorldSpace — мир Unity.
    /// </summary>
    public override Vector3 position
    {
        get
        {
            if (!TryGetLocalToTarget(out var matrix, out var canvas))
                return localPosition;
            return canvas.TargetToUnity(NVector2.Transform(NVector2.Zero, matrix), LocalZ);
        }
        set
        {
            if (parent is not RectTransform parentRect || !parentRect.TryGetLocalToTarget(out var parentMatrix, out var canvas)
                || !Matrix.Invert(parentMatrix, out var inverse))
            {
                localPosition = value;
                return;
            }
            NVector2 local = NVector2.Transform(canvas.UnityToTarget(value), inverse);
            localPosition = new Vector3(local.X, local.Y, value.z);
        }
    }

    public override void SetParent(Transform parent, bool worldPositionStays)
    {
        if (!worldPositionStays)
        {
            Native.SetParent(parent?.Native, false);
            return;
        }
        Vector3 keep = position;
        Native.SetParent(parent?.Native, false);
        position = keep;
    }

    /// <summary>Задать размер по оси, не трогая якоря.</summary>
    public void SetSizeWithCurrentAnchors(Axis axis, float size)
    {
        int i = (int)axis;
        Vector2 parentSize = parent is RectTransform p ? p.rect.size : Vector2.zero;
        Vector2 delta = _sizeDelta;
        delta[i] = size - parentSize[i] * (_anchorMax[i] - _anchorMin[i]);
        _sizeDelta = delta;
    }

    /// <summary>Прижать к краю родителя: inset — отступ от края, size — размер.</summary>
    public void SetInsetAndSizeFromParentEdge(Edge edge, float inset, float size)
    {
        int axis = edge is Edge.Top or Edge.Bottom ? 1 : 0;
        bool end = edge is Edge.Top or Edge.Right;
        float anchor = end ? 1f : 0f;
        Vector2 min = _anchorMin, max = _anchorMax;
        min[axis] = anchor;
        max[axis] = anchor;
        _anchorMin = min;
        _anchorMax = max;
        Vector2 sizeDelta = _sizeDelta;
        sizeDelta[axis] = size;
        _sizeDelta = sizeDelta;
        Vector2 position = _anchoredPosition;
        position[axis] = end ? -inset - size * (1f - _pivot[axis]) : inset + size * _pivot[axis];
        _anchoredPosition = position;
    }

    /// <summary>Углы в своих координатах: левый нижний, левый верхний, правый верхний, правый нижний.</summary>
    public void GetLocalCorners(Vector3[] fourCornersArray)
    {
        if (fourCornersArray is not { Length: >= 4 })
            throw new ArgumentException("Calling GetLocalCorners with an array that is null or has less than 4 elements.");
        Rect r = rect;
        fourCornersArray[0] = new Vector3(r.xMin, r.yMin, 0f);
        fourCornersArray[1] = new Vector3(r.xMin, r.yMax, 0f);
        fourCornersArray[2] = new Vector3(r.xMax, r.yMax, 0f);
        fourCornersArray[3] = new Vector3(r.xMax, r.yMin, 0f);
    }

    /// <summary>Углы в «мире» интерфейса (у Overlay — пиксели экрана, Y вверх).</summary>
    public void GetWorldCorners(Vector3[] fourCornersArray)
    {
        GetLocalCorners(fourCornersArray);
        if (!TryGetLocalToTarget(out var matrix, out var canvas))
            return;
        for (int i = 0; i < 4; i++)
        {
            var target = NVector2.Transform(new NVector2(fourCornersArray[i].x, fourCornersArray[i].y), matrix);
            fourCornersArray[i] = canvas.TargetToUnity(target, LocalZ);
        }
    }

    public void ForceUpdateRectTransforms()
    {
    }

    // ---------- Внутреннее ----------

    /// <summary>Canvas на этом объекте, если он корневой.</summary>
    internal Canvas OwnRootCanvas => gameObject.GetComponent<Canvas>() is { } canvas && canvas.isRootCanvas ? canvas : null;

    /// <summary>Матрица «свои координаты → координаты родителя».</summary>
    internal Matrix LocalMatrix
    {
        get
        {
            Vector3 local = localPosition;
            return Matrix.CreateScale(Native.Scale) * Matrix.CreateRotation(Native.Rotation) *
                   Matrix.CreateTranslation(local.x, local.y);
        }
    }

    /// <summary>
    /// Матрица «свои координаты → пиксели экрана игры (Y вниз)» для Overlay или «→ мир Unity» для WorldSpace.
    /// false — элемент не под Canvas.
    /// </summary>
    internal bool TryGetLocalToTarget(out Matrix matrix, out Canvas canvas)
    {
        var own = OwnRootCanvas;
        if (own is not null)
        {
            canvas = own;
            matrix = own.RootMatrix();
            return true;
        }
        if (parent is RectTransform parentRect && parentRect.TryGetLocalToTarget(out var parentMatrix, out canvas))
        {
            matrix = LocalMatrix * parentMatrix;
            return true;
        }
        matrix = Matrix.Identity;
        canvas = null;
        return false;
    }

    /// <summary>Точка экрана Unity (пиксели, Y вверх) → свои координаты.</summary>
    internal bool ScreenToLocal(Vector2 screenPoint, out Vector2 local)
    {
        local = Vector2.zero;
        if (!TryGetLocalToTarget(out var matrix, out var canvas) || !Matrix.Invert(matrix, out var inverse))
            return false;
        local = NVector2.Transform(canvas.ScreenToTarget(screenPoint), inverse);
        return true;
    }
}

/// <summary>Помощники RectTransform, как в Unity.</summary>
public static class RectTransformUtility
{
    /// <summary>Точка экрана (пиксели, (0,0) внизу слева) внутри прямоугольника?</summary>
    public static bool RectangleContainsScreenPoint(RectTransform rect, Vector2 screenPoint) =>
        rect is not null && rect.ScreenToLocal(screenPoint, out var local) && rect.rect.Contains(local);

    public static bool RectangleContainsScreenPoint(RectTransform rect, Vector2 screenPoint, Camera cam) =>
        RectangleContainsScreenPoint(rect, screenPoint);

    /// <summary>Точка экрана → координаты прямоугольника (относительно его pivot).</summary>
    public static bool ScreenPointToLocalPointInRectangle(RectTransform rect, Vector2 screenPoint, Camera cam, out Vector2 localPoint)
    {
        localPoint = Vector2.zero;
        return rect is not null && rect.ScreenToLocal(screenPoint, out localPoint);
    }

    public static bool ScreenPointToWorldPointInRectangle(RectTransform rect, Vector2 screenPoint, Camera cam, out Vector3 worldPoint)
    {
        worldPoint = Vector3.zero;
        if (rect is null || !rect.ScreenToLocal(screenPoint, out var local))
            return false;
        worldPoint = rect.TransformPoint(local);
        return true;
    }

    /// <summary>Мир → экран (для Overlay-интерфейса: где на экране объект мира).</summary>
    public static Vector2 WorldToScreenPoint(Camera cam, Vector3 worldPoint) =>
        (cam ?? Camera.main) is { } camera ? (Vector2)camera.WorldToScreenPoint(worldPoint) : (Vector2)worldPoint;
}
