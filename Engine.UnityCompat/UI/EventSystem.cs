using System.Collections.Generic;

namespace UnityEngine.EventSystems;

/// <summary>Основа компонентов интерфейса Unity. Методы жизненного цикла можно переопределять (protected override).</summary>
public class UIBehaviour : MonoBehaviour
{
    protected new virtual void Awake()
    {
    }

    protected virtual void OnEnable()
    {
    }

    protected new virtual void Start()
    {
    }

    protected virtual void OnDisable()
    {
    }

    protected new virtual void OnDestroy()
    {
    }

    public virtual bool IsActive() => isActiveAndEnabled;

    public bool IsDestroyed() => !IsAlive;
}

public enum MoveDirection
{
    Left = 0,
    Up = 1,
    Right = 2,
    Down = 3,
    None = 4,
}

/// <summary>Основа данных события интерфейса.</summary>
public abstract class AbstractEventData
{
    public virtual bool used { get; protected set; }

    public virtual void Use() => used = true;

    public virtual void Reset() => used = false;
}

public class BaseEventData : AbstractEventData
{
    public BaseEventData(EventSystem eventSystem)
    {
    }

    public GameObject selectedObject
    {
        get => EventSystem.current?.currentSelectedGameObject;
        set => EventSystem.current?.SetSelectedGameObject(value);
    }

    public BaseInputModule currentInputModule => null;
}

/// <summary>Что под курсором (первый элемент интерфейса).</summary>
public struct RaycastResult
{
    public GameObject gameObject;
    public float distance;
    public int depth;
    public int sortingOrder;
    public Vector3 worldPosition;
    public Vector2 screenPosition;

    public readonly bool isValid => gameObject is not null;

    public void Clear() => this = default;
}

/// <summary>Данные события мыши: позиция (пиксели экрана, (0,0) внизу слева), кнопка, смещение.</summary>
public class PointerEventData : BaseEventData
{
    public enum InputButton
    {
        Left = 0,
        Right = 1,
        Middle = 2,
    }

    public enum FramePressState
    {
        Pressed,
        Released,
        PressedAndReleased,
        NotChanged,
    }

    public PointerEventData(EventSystem eventSystem)
        : base(eventSystem)
    {
    }

    public Vector2 position { get; set; }
    public Vector2 delta { get; set; }
    public Vector2 pressPosition { get; set; }
    public Vector2 scrollDelta { get; set; }
    public InputButton button { get; set; }
    public int pointerId { get; set; } = -1;
    public int clickCount { get; set; }
    public float clickTime { get; set; }
    public bool dragging { get; set; }
    public bool eligibleForClick { get; set; }
    public bool useDragThreshold { get; set; } = true;
    public GameObject pointerEnter { get; set; }
    public GameObject pointerPress { get; set; }
    public GameObject rawPointerPress { get; set; }
    public GameObject pointerDrag { get; set; }
    public GameObject pointerClick { get; set; }
    public RaycastResult pointerCurrentRaycast { get; set; }
    public RaycastResult pointerPressRaycast { get; set; }
    public List<GameObject> hovered { get; } = new();

    public bool IsPointerMoving() => delta.sqrMagnitude > 0f;

    public bool IsScrolling() => scrollDelta.sqrMagnitude > 0f;
}

public interface IEventSystemHandler
{
}

public interface IPointerEnterHandler : IEventSystemHandler
{
    void OnPointerEnter(PointerEventData eventData);
}

public interface IPointerExitHandler : IEventSystemHandler
{
    void OnPointerExit(PointerEventData eventData);
}

public interface IPointerDownHandler : IEventSystemHandler
{
    void OnPointerDown(PointerEventData eventData);
}

public interface IPointerUpHandler : IEventSystemHandler
{
    void OnPointerUp(PointerEventData eventData);
}

public interface IPointerClickHandler : IEventSystemHandler
{
    void OnPointerClick(PointerEventData eventData);
}

public interface IBeginDragHandler : IEventSystemHandler
{
    void OnBeginDrag(PointerEventData eventData);
}

public interface IDragHandler : IEventSystemHandler
{
    void OnDrag(PointerEventData eventData);
}

public interface IEndDragHandler : IEventSystemHandler
{
    void OnEndDrag(PointerEventData eventData);
}

public interface IScrollHandler : IEventSystemHandler
{
    void OnScroll(PointerEventData eventData);
}

/// <summary>
/// Система событий интерфейса. Работает и без объекта EventSystem на сцене; EventSystem.current создаётся сам при обращении.
/// </summary>
public class EventSystem : UIBehaviour
{
    private static EventSystem s_current;
    private GameObject _selected;

    /// <summary>Текущая система событий (если на сцене её нет — создаётся объект «EventSystem»).</summary>
    public static EventSystem current
    {
        get
        {
            if (s_current is not null && s_current.IsAlive)
                return s_current;
            s_current = UnityRuntime.FindObjectOfType<EventSystem>(true);
            if (s_current is null && UnityRuntime.CurrentScene is not null)
                s_current = new GameObject("EventSystem").AddComponent<EventSystem>();
            return s_current;
        }
        set => s_current = value;
    }

    public GameObject currentSelectedGameObject => _selected;

    public GameObject firstSelectedGameObject { get; set; }

    public bool sendNavigationEvents { get; set; } = true;

    public int pixelDragThreshold { get; set; } = 10;

    public bool alreadySelecting => false;

    public void SetSelectedGameObject(GameObject selected) => _selected = selected;

    public void SetSelectedGameObject(GameObject selected, BaseEventData pointer) => _selected = selected;

    /// <summary>Курсор над элементом интерфейса (у которого raycastTarget).</summary>
    public bool IsPointerOverGameObject() => UI.UISystem.PointerOverUI;

    public bool IsPointerOverGameObject(int pointerId) => UI.UISystem.PointerOverUI;

    /// <summary>Все элементы интерфейса под точкой (сверху вниз).</summary>
    public void RaycastAll(PointerEventData eventData, List<RaycastResult> raycastResults) =>
        UI.UISystem.RaycastAll(eventData.position, raycastResults);

    internal static void ClearCurrent() => s_current = null;
}

public abstract class BaseInputModule : UIBehaviour
{
}

/// <summary>Модуль ввода (здесь мышь обрабатывается сама — компонент нужен только для совместимости).</summary>
public class StandaloneInputModule : BaseInputModule
{
}

/// <summary>Вызов событий интерфейса из кода.</summary>
public static class ExecuteEvents
{
    public delegate void EventFunction<T1>(T1 handler, BaseEventData eventData);

    public static readonly EventFunction<IPointerEnterHandler> pointerEnterHandler = (h, e) => h.OnPointerEnter((PointerEventData)e);
    public static readonly EventFunction<IPointerExitHandler> pointerExitHandler = (h, e) => h.OnPointerExit((PointerEventData)e);
    public static readonly EventFunction<IPointerDownHandler> pointerDownHandler = (h, e) => h.OnPointerDown((PointerEventData)e);
    public static readonly EventFunction<IPointerUpHandler> pointerUpHandler = (h, e) => h.OnPointerUp((PointerEventData)e);
    public static readonly EventFunction<IPointerClickHandler> pointerClickHandler = (h, e) => h.OnPointerClick((PointerEventData)e);
    public static readonly EventFunction<IBeginDragHandler> beginDragHandler = (h, e) => h.OnBeginDrag((PointerEventData)e);
    public static readonly EventFunction<IDragHandler> dragHandler = (h, e) => h.OnDrag((PointerEventData)e);
    public static readonly EventFunction<IEndDragHandler> endDragHandler = (h, e) => h.OnEndDrag((PointerEventData)e);
    public static readonly EventFunction<IScrollHandler> scrollHandler = (h, e) => h.OnScroll((PointerEventData)e);

    /// <summary>Вызвать событие у всех подходящих компонентов объекта. true — кто-то обработал.</summary>
    public static bool Execute<T>(GameObject target, BaseEventData eventData, EventFunction<T> functor) where T : IEventSystemHandler
    {
        if (target is null || !target.IsAlive)
            return false;
        bool handled = false;
        foreach (var component in target.Native.Components.ToArrayCopy())
        {
            if (component is not T handler || !UI.UISystem.IsHandlerActive(component))
                continue;
            try
            {
                functor(handler, eventData);
            }
            catch (System.Exception exception)
            {
                Debug.LogException(exception);
            }
            handled = true;
        }
        return handled;
    }

    /// <summary>Вызвать у первого объекта вверх по иерархии, у которого есть такой обработчик.</summary>
    public static GameObject ExecuteHierarchy<T>(GameObject root, BaseEventData eventData, EventFunction<T> callbackFunction)
        where T : IEventSystemHandler
    {
        var target = GetEventHandler<T>(root);
        if (target is not null)
            Execute(target, eventData, callbackFunction);
        return target;
    }

    /// <summary>Первый объект вверх по иерархии (начиная с root), у которого есть обработчик T.</summary>
    public static GameObject GetEventHandler<T>(GameObject root) where T : IEventSystemHandler
    {
        for (var t = root?.Native.Transform; t is not null; t = t.Parent)
        {
            if (t.GameObject.IsDestroyed)
                return null;
            if (CanHandleEvent<T>(GameObject.Wrap(t.GameObject)))
                return GameObject.Wrap(t.GameObject);
        }
        return null;
    }

    public static bool CanHandleEvent<T>(GameObject go) where T : IEventSystemHandler
    {
        if (go is null || !go.IsAlive)
            return false;
        foreach (var component in go.Native.Components)
        {
            if (component is T && UI.UISystem.IsHandlerActive(component))
                return true;
        }
        return false;
    }

    private static Engine.Scenes.Component[] ToArrayCopy(this IReadOnlyList<Engine.Scenes.Component> list)
    {
        var copy = new Engine.Scenes.Component[list.Count];
        for (int i = 0; i < copy.Length; i++)
            copy[i] = list[i];
        return copy;
    }
}
