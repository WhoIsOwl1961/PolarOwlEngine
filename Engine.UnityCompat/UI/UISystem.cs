using System;
using System.Collections.Generic;
using System.Linq;
using Engine.Graphics;
using Engine.Input;
using UnityEngine.EventSystems;
using EngineComponent = Engine.Scenes.Component;
using EngineScene = Engine.Scenes.Scene;
using Matrix = System.Numerics.Matrix3x2;
using NVector2 = System.Numerics.Vector2;

namespace UnityEngine.UI;

/// <summary>
/// Интерфейс Unity: отрисовка холстов, раскладки, луч мыши и события (наведение, нажатие, клик, перетаскивание, колесо).
/// Мышь над элементом с raycastTarget «съедается» интерфейсом: OnMouseDown по спрайтам мира не срабатывает.
/// </summary>
internal static class UISystem
{
    private const float DragThreshold = 6f;

    private static readonly List<GameObject> s_hovered = new();
    private static PointerEventData s_pointer;
    private static GameObject s_pressHit;
    private static GameObject s_pressTarget;
    private static GameObject s_clickTarget;
    private static GameObject s_dragTarget;
    private static bool s_dragging;
    private static float s_lastClickTime = -10f;

    /// <summary>Курсор сейчас над элементом интерфейса.</summary>
    public static bool PointerOverUI { get; private set; }

    public static void Reset()
    {
        s_hovered.Clear();
        s_pointer = null;
        s_pressHit = s_pressTarget = s_clickTarget = s_dragTarget = null;
        s_dragging = false;
        PointerOverUI = false;
    }

    /// <summary>Компонент может получать события: не выключен.</summary>
    public static bool IsHandlerActive(EngineComponent component) => component switch
    {
        Behaviour behaviour => behaviour.isActiveAndEnabled,
        _ => component.IsActiveAndEnabled,
    };

    // ---------- Отрисовка ----------

    public static void RenderCanvas(Canvas canvas, SpriteBatch batch)
    {
        var root = canvas.rectTransform;
        ApplyLayout(root);
        DrawNode(root, canvas.RootMatrix(), 1f, true, batch);
    }

    private static void DrawNode(RectTransform node, Matrix matrix, float alpha, bool interactable, SpriteBatch batch)
    {
        var native = node.gameObject.Native;
        if (!native.IsActive || native.IsDestroyed)
            return;
        var components = native.Components;
        for (int i = 0; i < components.Count; i++)
        {
            if (components[i] is CanvasGroup { isActiveAndEnabled: true } group)
            {
                alpha = group.ignoreParentGroups ? group.alpha : alpha * group.alpha;
                interactable &= group.interactable;
            }
        }
        if (alpha <= 0f)
            return;
        for (int i = 0; i < components.Count; i++)
        {
            switch (components[i])
            {
                case Selectable selectable:
                    selectable.Refresh(interactable);
                    break;
            }
        }
        for (int i = 0; i < components.Count; i++)
        {
            if (components[i] is Graphic { enabled: true } graphic)
                graphic.Draw(batch, matrix, alpha);
        }
        var children = native.Transform.Children;
        for (int i = 0; i < children.Count; i++)
        {
            if (Transform.Wrap(children[i]) is RectTransform child)
                DrawNode(child, child.LocalMatrix * matrix, alpha, interactable, batch);
        }
    }

    // ---------- Раскладки ----------

    /// <summary>Подогнать размеры (ContentSizeFitter) и расставить детей раскладок во всём поддереве.</summary>
    public static void ApplyLayout(RectTransform root)
    {
        if (root is null)
            return;
        Fit(root);
        Arrange(root);
    }

    private static void Fit(RectTransform node)
    {
        foreach (Transform child in node)
        {
            if (child is RectTransform rect && child.gameObject.activeSelf)
                Fit(rect);
        }
        if (node.gameObject.GetComponent<ContentSizeFitter>() is { enabled: true } fitter)
            fitter.Fit();
    }

    private static void Arrange(RectTransform node)
    {
        if (node.gameObject.GetComponent<LayoutGroup>() is { enabled: true } group)
            group.Arrange();
        foreach (Transform child in node)
        {
            if (child is RectTransform rect && child.gameObject.activeSelf)
                Arrange(rect);
        }
    }

    /// <summary>Естественный размер элемента: раскладка детей, текст или картинка.</summary>
    public static Vector2 PreferredSize(RectTransform rect, float widthLimit)
    {
        var go = rect.gameObject;
        if (go.GetComponent<LayoutGroup>() is { enabled: true } group)
            return group.PreferredSize();
        if (go.GetComponent<Graphic>() is { } graphic)
        {
            var element = go.GetComponent<LayoutElement>();
            Vector2 size = graphic.PreferredSize(widthLimit > 0f ? widthLimit : -1f);
            if (element is { preferredWidth: >= 0f })
                size.x = element.preferredWidth;
            if (element is { preferredHeight: >= 0f })
                size.y = element.preferredHeight;
            return size;
        }
        return rect.rect.size;
    }

    // ---------- Луч мыши ----------

    private readonly record struct Candidate(Graphic Graphic, Matrix Matrix, Canvas Canvas);

    /// <summary>Все элементы с raycastTarget под точкой экрана Unity, сверху вниз.</summary>
    public static void RaycastAll(Vector2 screenPoint, List<RaycastResult> results)
    {
        results.Clear();
        foreach (var candidate in Hits(screenPoint))
        {
            results.Add(new RaycastResult
            {
                gameObject = candidate.Graphic.gameObject,
                screenPosition = screenPoint,
                sortingOrder = candidate.Canvas.sortingOrder,
                depth = results.Count,
            });
        }
    }

    private static IEnumerable<Candidate> Hits(Vector2 screenPoint)
    {
        var scene = UnityRuntime.CurrentScene;
        if (scene is null)
            yield break;
        var canvases = Canvas.All
            .Where(c => c.IsAlive && ReferenceEquals(c.NativeGameObject.Scene, scene) && c.isActiveAndEnabled && c.isRootCanvas)
            .Select((c, index) => (Canvas: c, Index: index))
            .OrderByDescending(c => c.Canvas.sortingOrder)
            .ThenByDescending(c => c.Index)
            .Select(c => c.Canvas)
            .ToList();

        var list = new List<Candidate>();
        foreach (var canvas in canvases)
        {
            list.Clear();
            var root = canvas.rectTransform;
            ApplyLayout(root);
            Collect(root, canvas.RootMatrix(), canvas, list);
            NVector2 target = canvas.ScreenToTarget(screenPoint);
            for (int i = list.Count - 1; i >= 0; i--)
            {
                var candidate = list[i];
                if (!Matrix.Invert(candidate.Matrix, out var inverse))
                    continue;
                Vector2 local = NVector2.Transform(target, inverse);
                if (candidate.Graphic.Raycast(local))
                    yield return candidate;
            }
        }
    }

    private static void Collect(RectTransform node, Matrix matrix, Canvas canvas, List<Candidate> list)
    {
        var native = node.gameObject.Native;
        if (!native.IsActive || native.IsDestroyed)
            return;
        var components = native.Components;
        for (int i = 0; i < components.Count; i++)
        {
            if (components[i] is CanvasGroup { isActiveAndEnabled: true, blocksRaycasts: false })
                return;
        }
        for (int i = 0; i < components.Count; i++)
        {
            if (components[i] is Graphic { enabled: true, raycastTarget: true } graphic)
                list.Add(new Candidate(graphic, matrix, canvas));
        }
        var children = native.Transform.Children;
        for (int i = 0; i < children.Count; i++)
        {
            if (Transform.Wrap(children[i]) is RectTransform child)
                Collect(child, child.LocalMatrix * matrix, canvas, list);
        }
    }

    // ---------- События мыши ----------

    /// <summary>Раз в кадр (из служебного объекта сцены). true — мышь над интерфейсом.</summary>
    public static bool ProcessPointer(EngineScene scene, Mouse mouse)
    {
        var game = UnityRuntime.Game;
        if (game is null)
            return false;
        var position = new Vector2(mouse.Position.X, game.ScreenHeight - mouse.Position.Y);
        GameObject hit = null;
        if (mouse.IsInsideScreen)
        {
            foreach (var candidate in Hits(position))
            {
                hit = candidate.Graphic.gameObject;
                break;
            }
        }
        PointerOverUI = hit is not null;
        if (PointerOverUI)
            mouse.MarkOverUI();

        var data = s_pointer ??= new PointerEventData(null);
        data.Reset();
        data.position = position;
        data.delta = new Vector2(mouse.Delta.X, -mouse.Delta.Y);
        data.scrollDelta = new Vector2(0f, mouse.ScrollDelta);
        data.button = PointerEventData.InputButton.Left;
        data.pointerCurrentRaycast = new RaycastResult { gameObject = hit, screenPosition = position };
        data.pointerEnter = hit;

        UpdateHover(hit, data);

        if (mouse.WasPressed(MouseButton.Left) && hit is not null)
        {
            float now = Time.unscaledTime;
            data.clickCount = now - s_lastClickTime < 0.3f ? data.clickCount + 1 : 1;
            data.pressPosition = position;
            data.pointerPressRaycast = data.pointerCurrentRaycast;
            data.eligibleForClick = true;
            s_pressHit = hit;
            s_pressTarget = ExecuteEvents.ExecuteHierarchy(hit, data, ExecuteEvents.pointerDownHandler);
            s_clickTarget = ExecuteEvents.GetEventHandler<IPointerClickHandler>(hit);
            s_dragTarget = ExecuteEvents.GetEventHandler<IDragHandler>(hit);
            s_dragging = false;
            data.pointerPress = s_pressTarget ?? s_clickTarget;
            data.rawPointerPress = hit;
            data.pointerDrag = s_dragTarget;
        }

        if (s_pressHit is not null && mouse.IsDown(MouseButton.Left) && s_dragTarget is not null && s_dragTarget.IsAlive)
        {
            if (!s_dragging && (position - data.pressPosition).sqrMagnitude >= DragThreshold * DragThreshold)
            {
                s_dragging = true;
                data.dragging = true;
                var begin = ExecuteEvents.GetEventHandler<IBeginDragHandler>(s_pressHit);
                if (begin is not null)
                    ExecuteEvents.Execute(begin, data, ExecuteEvents.beginDragHandler);
            }
            if (s_dragging && data.IsPointerMoving())
                ExecuteEvents.Execute(s_dragTarget, data, ExecuteEvents.dragHandler);
        }

        if (mouse.WasReleased(MouseButton.Left) && s_pressHit is not null)
        {
            var upTarget = ExecuteEvents.GetEventHandler<IPointerUpHandler>(s_pressHit);
            if (upTarget is not null)
                ExecuteEvents.Execute(upTarget, data, ExecuteEvents.pointerUpHandler);
            if (s_clickTarget is not null && hit is not null && !s_dragging
                && ReferenceEquals(ExecuteEvents.GetEventHandler<IPointerClickHandler>(hit), s_clickTarget))
            {
                s_lastClickTime = Time.unscaledTime;
                ExecuteEvents.Execute(s_clickTarget, data, ExecuteEvents.pointerClickHandler);
            }
            if (s_dragging)
            {
                var end = ExecuteEvents.GetEventHandler<IEndDragHandler>(s_pressHit);
                if (end is not null)
                    ExecuteEvents.Execute(end, data, ExecuteEvents.endDragHandler);
            }
            s_pressHit = s_pressTarget = s_clickTarget = s_dragTarget = null;
            s_dragging = false;
            data.dragging = false;
            data.pointerPress = null;
            data.pointerDrag = null;
        }

        if (hit is not null && mouse.ScrollDelta != 0f)
            ExecuteEvents.ExecuteHierarchy(hit, data, ExecuteEvents.scrollHandler);

        return PointerOverUI;
    }

    /// <summary>Наведение: OnPointerExit у тех, с кого ушли, OnPointerEnter у новых (от корня к листу).</summary>
    private static void UpdateHover(GameObject hit, PointerEventData data)
    {
        var chain = new List<GameObject>();
        for (var t = hit?.Native.Transform; t is not null; t = t.Parent)
            chain.Add(GameObject.Wrap(t.GameObject));

        for (int i = 0; i < s_hovered.Count; i++)
        {
            var old = s_hovered[i];
            if (!chain.Contains(old) && old.IsAlive)
                ExecuteEvents.Execute(old, data, ExecuteEvents.pointerExitHandler);
        }
        for (int i = chain.Count - 1; i >= 0; i--)
        {
            if (!s_hovered.Contains(chain[i]))
                ExecuteEvents.Execute(chain[i], data, ExecuteEvents.pointerEnterHandler);
        }
        s_hovered.Clear();
        s_hovered.AddRange(chain);
        data.hovered.Clear();
        data.hovered.AddRange(chain);
    }
}
