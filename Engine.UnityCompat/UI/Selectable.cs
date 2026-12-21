using System;
using System.Collections.Generic;
using UnityEngine.Events;
using UnityEngine.EventSystems;

namespace UnityEngine.UI;

/// <summary>Цвета состояний кнопки.</summary>
[Serializable]
public struct ColorBlock : IEquatable<ColorBlock>
{
    public Color normalColor { get; set; }
    public Color highlightedColor { get; set; }
    public Color pressedColor { get; set; }
    public Color selectedColor { get; set; }
    public Color disabledColor { get; set; }
    public float colorMultiplier { get; set; }
    public float fadeDuration { get; set; }

    public static ColorBlock defaultColorBlock => new()
    {
        normalColor = new Color32(255, 255, 255, 255),
        highlightedColor = new Color32(245, 245, 245, 255),
        pressedColor = new Color32(200, 200, 200, 255),
        selectedColor = new Color32(245, 245, 245, 255),
        disabledColor = new Color32(200, 200, 200, 128),
        colorMultiplier = 1f,
        fadeDuration = 0.1f,
    };

    public readonly bool Equals(ColorBlock other) =>
        normalColor == other.normalColor && highlightedColor == other.highlightedColor && pressedColor == other.pressedColor
        && selectedColor == other.selectedColor && disabledColor == other.disabledColor
        && colorMultiplier == other.colorMultiplier && fadeDuration == other.fadeDuration;

    public override readonly bool Equals(object obj) => obj is ColorBlock other && Equals(other);

    public override readonly int GetHashCode() => HashCode.Combine(normalColor, highlightedColor, pressedColor, disabledColor);
}

/// <summary>Спрайты состояний (для Transition.SpriteSwap).</summary>
[Serializable]
public struct SpriteState
{
    public Sprite highlightedSprite { get; set; }
    public Sprite pressedSprite { get; set; }
    public Sprite selectedSprite { get; set; }
    public Sprite disabledSprite { get; set; }
}

/// <summary>Навигация клавиатурой (здесь не используется).</summary>
[Serializable]
public struct Navigation
{
    public enum Mode
    {
        None = 0,
        Horizontal = 1,
        Vertical = 2,
        Automatic = 3,
        Explicit = 4,
    }

    public Mode mode { get; set; }

    public static Navigation defaultNavigation => new() { mode = Mode.Automatic };
}

/// <summary>
/// Основа кликабельных элементов: interactable, подсветка при наведении и нажатии (ColorTint или SpriteSwap).
/// </summary>
public class Selectable : UIBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerEnterHandler, IPointerExitHandler
{
    public enum Transition
    {
        None = 0,
        ColorTint = 1,
        SpriteSwap = 2,
        Animation = 3,
    }

    protected enum SelectionState
    {
        Normal = 0,
        Highlighted = 1,
        Pressed = 2,
        Selected = 3,
        Disabled = 4,
    }

    [NonSerialized] private bool _inside;
    [NonSerialized] private bool _down;
    [NonSerialized] private bool _groupsAllow = true;
    [NonSerialized] private SelectionState? _shownState;
    [NonSerialized] private Sprite _normalSprite;
    private bool _interactable = true;
    private Graphic _targetGraphic;

    public bool interactable
    {
        get => _interactable;
        set => _interactable = value;
    }

    public Transition transition { get; set; } = Transition.ColorTint;

    public ColorBlock colors { get; set; } = ColorBlock.defaultColorBlock;

    public SpriteState spriteState { get; set; }

    public Navigation navigation { get; set; } = Navigation.defaultNavigation;

    public AnimationTriggers animationTriggers { get; set; } = new();

    /// <summary>Что подсвечивать. Не задано — Graphic на этом же объекте (обычно Image).</summary>
    public Graphic targetGraphic
    {
        get => _targetGraphic ?? GetComponent<Graphic>();
        set => _targetGraphic = value;
    }

    public Image image
    {
        get => targetGraphic as Image;
        set => targetGraphic = value;
    }

    public static Selectable[] allSelectablesArray => UnityRuntime.FindObjectsOfType<Selectable>(false).ToArray();

    /// <summary>Можно ли нажать (учитывает CanvasGroup.interactable родителей).</summary>
    public virtual bool IsInteractable() => _interactable && _groupsAllow && isActiveAndEnabled;

    public virtual void Select() => EventSystem.current?.SetSelectedGameObject(gameObject);

    protected bool IsHighlighted() => _inside && !_down;

    protected bool IsPressed() => _inside && _down;

    protected SelectionState currentSelectionState =>
        !IsInteractable() ? SelectionState.Disabled
        : _down && _inside ? SelectionState.Pressed
        : _inside ? SelectionState.Highlighted
        : SelectionState.Normal;

    public virtual void OnPointerDown(PointerEventData eventData)
    {
        if (eventData.button == PointerEventData.InputButton.Left && IsInteractable())
            _down = true;
    }

    public virtual void OnPointerUp(PointerEventData eventData)
    {
        if (eventData.button == PointerEventData.InputButton.Left)
            _down = false;
    }

    public virtual void OnPointerEnter(PointerEventData eventData) => _inside = true;

    public virtual void OnPointerExit(PointerEventData eventData) => _inside = false;

    /// <summary>Перед отрисовкой: применить подсветку по состоянию.</summary>
    internal virtual void Refresh(bool groupsInteractable)
    {
        _groupsAllow = groupsInteractable;
        var state = currentSelectionState;
        if (_shownState == state)
            return;
        bool instant = _shownState is null;
        _shownState = state;
        DoStateTransition(state, instant);
    }

    protected virtual void DoStateTransition(SelectionState state, bool instant)
    {
        var graphic = targetGraphic;
        if (graphic is null)
            return;
        switch (transition)
        {
            case Transition.ColorTint:
                var block = colors;
                Color tint = state switch
                {
                    SelectionState.Highlighted => block.highlightedColor,
                    SelectionState.Pressed => block.pressedColor,
                    SelectionState.Selected => block.selectedColor,
                    SelectionState.Disabled => block.disabledColor,
                    _ => block.normalColor,
                };
                graphic.CrossFadeColor(tint * block.colorMultiplier, instant ? 0f : block.fadeDuration, true, true);
                break;
            case Transition.SpriteSwap when graphic is Image swapImage:
                _normalSprite ??= swapImage.sprite;
                var sprites = spriteState;
                swapImage.sprite = state switch
                {
                    SelectionState.Highlighted => sprites.highlightedSprite ?? _normalSprite,
                    SelectionState.Pressed => sprites.pressedSprite ?? _normalSprite,
                    SelectionState.Selected => sprites.selectedSprite ?? _normalSprite,
                    SelectionState.Disabled => sprites.disabledSprite ?? _normalSprite,
                    _ => _normalSprite,
                };
                break;
        }
    }
}

/// <summary>Имена триггеров для Transition.Animation (здесь не используются).</summary>
[Serializable]
public class AnimationTriggers
{
    public string normalTrigger { get; set; } = "Normal";
    public string highlightedTrigger { get; set; } = "Highlighted";
    public string pressedTrigger { get; set; } = "Pressed";
    public string selectedTrigger { get; set; } = "Selected";
    public string disabledTrigger { get; set; } = "Disabled";
}

/// <summary>Кнопка: onClick.AddListener(() => ...).</summary>
public class Button : Selectable, IPointerClickHandler
{
    [Serializable]
    public class ButtonClickedEvent : UnityEvent
    {
    }

    public ButtonClickedEvent onClick { get; set; } = new();

    public virtual void OnPointerClick(PointerEventData eventData)
    {
        if (eventData.button == PointerEventData.InputButton.Left)
            Press();
    }

    private void Press()
    {
        if (IsInteractable())
            onClick.Invoke();
    }
}

/// <summary>Переключатель: isOn, onValueChanged, graphic (галочка), group.</summary>
public class Toggle : Selectable, IPointerClickHandler
{
    public enum ToggleTransition
    {
        None = 0,
        Fade = 1,
    }

    [Serializable]
    public class ToggleEvent : UnityEvent<bool>
    {
    }

    private bool _isOn = true;
    private ToggleGroup _group;

    public ToggleEvent onValueChanged { get; set; } = new();

    /// <summary>Галочка: видна, когда isOn.</summary>
    public Graphic graphic { get; set; }

    public ToggleTransition toggleTransition { get; set; } = ToggleTransition.Fade;

    public ToggleGroup group
    {
        get => _group;
        set
        {
            _group?.UnregisterToggle(this);
            _group = value;
            _group?.RegisterToggle(this);
            if (_group is not null && _isOn)
                _group.NotifyToggleOn(this);
        }
    }

    public bool isOn
    {
        get => _isOn;
        set => Set(value, true);
    }

    public void SetIsOnWithoutNotify(bool value) => Set(value, false);

    public virtual void OnPointerClick(PointerEventData eventData)
    {
        if (eventData.button != PointerEventData.InputButton.Left || !IsInteractable())
            return;
        if (_isOn && _group is not null && !_group.allowSwitchOff)
            return;
        isOn = !_isOn;
    }

    internal override void Refresh(bool groupsInteractable)
    {
        base.Refresh(groupsInteractable);
        graphic?.CrossFadeAlpha(_isOn ? 1f : 0f, 0f, true);
    }

    private void Set(bool value, bool notify)
    {
        if (_isOn == value)
            return;
        _isOn = value;
        if (value && _group is not null)
            _group.NotifyToggleOn(this, notify);
        if (notify)
            onValueChanged.Invoke(value);
    }
}

/// <summary>Группа переключателей: включён только один.</summary>
public class ToggleGroup : UIBehaviour
{
    private readonly List<Toggle> _toggles = new();

    public bool allowSwitchOff { get; set; }

    public void RegisterToggle(Toggle toggle)
    {
        if (!_toggles.Contains(toggle))
            _toggles.Add(toggle);
    }

    public void UnregisterToggle(Toggle toggle) => _toggles.Remove(toggle);

    public void NotifyToggleOn(Toggle toggle, bool sendCallback = true)
    {
        foreach (var other in _toggles.ToArray())
        {
            if (!ReferenceEquals(other, toggle) && other.isOn)
            {
                if (sendCallback)
                    other.isOn = false;
                else
                    other.SetIsOnWithoutNotify(false);
            }
        }
    }

    public bool AnyTogglesOn() => _toggles.Exists(t => t.isOn);

    public IEnumerable<Toggle> ActiveToggles() => _toggles.FindAll(t => t.isOn);

    public Toggle GetFirstActiveToggle() => _toggles.Find(t => t.isOn);

    public void SetAllTogglesOff(bool sendCallback = true)
    {
        foreach (var toggle in _toggles.ToArray())
        {
            if (sendCallback)
                toggle.isOn = false;
            else
                toggle.SetIsOnWithoutNotify(false);
        }
    }
}

/// <summary>Ползунок: value от minValue до maxValue, fillRect (заполнение), handleRect (ручка), onValueChanged.</summary>
public class Slider : Selectable, IDragHandler
{
    public enum Direction
    {
        LeftToRight = 0,
        RightToLeft = 1,
        BottomToTop = 2,
        TopToBottom = 3,
    }

    [Serializable]
    public class SliderEvent : UnityEvent<float>
    {
    }

    private float _minValue;
    private float _maxValue = 1f;
    private float _value;

    public SliderEvent onValueChanged { get; set; } = new();

    public RectTransform fillRect { get; set; }

    public RectTransform handleRect { get; set; }

    public Direction direction { get; set; } = Direction.LeftToRight;

    public bool wholeNumbers { get; set; }

    public float minValue
    {
        get => _minValue;
        set
        {
            _minValue = value;
            Set(_value, false);
        }
    }

    public float maxValue
    {
        get => _maxValue;
        set
        {
            _maxValue = value;
            Set(_value, false);
        }
    }

    public float value
    {
        get => wholeNumbers ? MathF.Round(_value) : _value;
        set => Set(value, true);
    }

    /// <summary>Значение в долях 0..1.</summary>
    public float normalizedValue
    {
        get => Mathf.Approximately(_minValue, _maxValue) ? 0f : Mathf.InverseLerp(_minValue, _maxValue, value);
        set => this.value = Mathf.Lerp(_minValue, _maxValue, value);
    }

    public void SetValueWithoutNotify(float input) => Set(input, false);

    public override void OnPointerDown(PointerEventData eventData)
    {
        base.OnPointerDown(eventData);
        if (eventData.button == PointerEventData.InputButton.Left && IsInteractable())
            UpdateDrag(eventData.position);
    }

    public virtual void OnDrag(PointerEventData eventData)
    {
        if (eventData.button == PointerEventData.InputButton.Left && IsInteractable())
            UpdateDrag(eventData.position);
    }

    internal override void Refresh(bool groupsInteractable)
    {
        base.Refresh(groupsInteractable);
        UpdateVisuals();
    }

    private bool Vertical => direction is Direction.BottomToTop or Direction.TopToBottom;

    private bool Reversed => direction is Direction.RightToLeft or Direction.TopToBottom;

    private void UpdateDrag(Vector2 screenPoint)
    {
        var area = (handleRect?.parent as RectTransform) ?? (fillRect?.parent as RectTransform) ?? rectTransformOfSelf;
        if (area is null || !area.ScreenToLocal(screenPoint, out var local))
            return;
        Rect rect = area.rect;
        int axis = Vertical ? 1 : 0;
        float size = rect.size[axis];
        if (size <= 0f)
            return;
        float normalized = Mathf.Clamp01((local[axis] - rect.min[axis]) / size);
        normalizedValue = Reversed ? 1f - normalized : normalized;
    }

    private RectTransform rectTransformOfSelf => gameObject.EnsureRectTransform();

    private void Set(float input, bool notify)
    {
        float clamped = Mathf.Clamp(input, MathF.Min(_minValue, _maxValue), MathF.Max(_minValue, _maxValue));
        if (wholeNumbers)
            clamped = MathF.Round(clamped);
        if (clamped == _value)
            return;
        _value = clamped;
        UpdateVisuals();
        if (notify)
            onValueChanged.Invoke(clamped);
    }

    private void UpdateVisuals()
    {
        float n = normalizedValue;
        int axis = Vertical ? 1 : 0;
        if (fillRect is not null)
        {
            Vector2 min = Vector2.zero, max = Vector2.one;
            if (Reversed)
                min[axis] = 1f - n;
            else
                max[axis] = n;
            fillRect.anchorMin = min;
            fillRect.anchorMax = max;
        }
        if (handleRect is not null)
        {
            Vector2 min = Vector2.zero, max = Vector2.one;
            float position = Reversed ? 1f - n : n;
            min[axis] = position;
            max[axis] = position;
            handleRect.anchorMin = min;
            handleRect.anchorMax = max;
        }
    }
}
