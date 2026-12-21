using System.Numerics;
using Engine.Graphics;
using Engine.Input;

namespace Engine.UI;

/// <summary>
/// Холст интерфейса: корень дерева элементов, мышь, фокус клавиатуры, курсор.
/// Их два вида: Game.UI — поверх всего (меню паузы, настройки), Scene.UI — интерфейс сцены (HUD).
/// Координаты — пиксели экрана игры (как у Mouse.Position), левый верхний угол — (0, 0).
///
/// Пример:
///   var menu = UI.Add(new StackPanel { Anchor = new(0.5f, 0.5f), Pivot = new(0.5f, 0.5f), ShowBackground = true });
///   menu.Add(new Button("Играть", () => Game.LoadScene(new LevelScene())));
/// </summary>
public sealed class UICanvas
{
    private readonly Game _game;
    private readonly UIKeyboard _keyboard;
    private UIElement? _hovered;
    private UIElement? _pressed;

    internal UICanvas(Game game)
    {
        _game = game;
        _keyboard = new UIKeyboard(game);
        Root = new UIElement { Name = "Root", BlocksMouse = false, Stretch = true };
        Root.MakeRoot(this);
    }

    /// <summary>Корень: элементы, добавленные через Add, — его дети. Занимает весь экран.</summary>
    public UIElement Root { get; }

    /// <summary>Цвета, шрифт и скругление. По умолчанию — общая UITheme.Default.</summary>
    public UITheme Theme { get; set; } = UITheme.Default;

    /// <summary>Скрытый холст не рисуется и не получает ввод.</summary>
    public bool Visible { get; set; } = true;

    /// <summary>Элемент, который получает клавиатуру (активное поле ввода), или null.</summary>
    public UIElement? Focused { get; private set; }

    /// <summary>Нажимаемый элемент под курсором или null.</summary>
    public UIElement? Hovered => _hovered;

    /// <summary>Шрифт по умолчанию: из темы или встроенный.</summary>
    public Font Font => Theme.Font ?? _game.Content.DefaultFont;

    public Game Game => _game;

    public T Add<T>(T element) where T : UIElement => Root.Add(element);

    /// <summary>Убрать элемент с холста (с любого уровня вложенности).</summary>
    public bool Remove(UIElement element) =>
        element.Canvas == this && element.Parent is { } parent && parent.Remove(element);

    public void Clear() => Root.ClearChildren();

    public UIElement? FindByName(string name) => Root.FindByName(name);

    /// <summary>Дать элементу клавиатуру (null — снять фокус).</summary>
    public void Focus(UIElement? element)
    {
        if (element is not null && (element.Canvas != this || !element.IsFocusable))
            element = null;
        if (ReferenceEquals(element, Focused))
            return;
        var previous = Focused;
        Focused = element;
        previous?.OnFocusLost();
        element?.OnFocusGained();
    }

    internal void Update(float dt)
    {
        if (!Visible)
        {
            ResetInteraction();
            return;
        }

        var mouse = _game.Mouse;
        using (CpuProfiler.Scope("UI.Layout")) Root.Arrange(new RectF(0f, 0f, _game.ScreenWidth, _game.ScreenHeight));

        // Что под курсором. Если мышь уже забрал верхний холст — нам она не достаётся.
        UIElement? hit = null;
        if (mouse.IsInsideScreen && !mouse.IsOverUI)
        {
            using (CpuProfiler.Scope("UI.HitTest")) hit = Root.HitTest(mouse.Position);
            if (hit is not null)
                mouse.MarkOverUI();
        }
        // Зажатый ползунок держит мышь, даже когда курсор ушёл за него: игра клик не получит.
        if (_pressed is not null)
            mouse.MarkOverUI();

        UIElement? target = FindInteractive(hit);
        SetHovered(target);

        if (mouse.WasPressed(MouseButton.Left))
        {
            if (target is not null)
            {
                SetPressed(target);
                Focus(target.IsFocusable ? target : null);
                using (CpuProfiler.Scope(target, "OnMouseDown", "UI")) target.OnMouseDown(mouse.Position);
            }
            else
            {
                Focus(null); // клик мимо поля ввода снимает фокус
            }
        }

        if (_pressed is not null)
        {
            if (_pressed.Canvas != this)
            {
                SetPressed(null);
            }
            else if (mouse.IsDown(MouseButton.Left))
            {
                using (CpuProfiler.Scope(_pressed, "OnMouseDrag", "UI")) _pressed.OnMouseDrag(mouse.Position);
            }
            else
            {
                var released = _pressed;
                SetPressed(null);
                if (ReferenceEquals(released, target))
                    using (CpuProfiler.Scope(released, "OnClick", "UI")) released.OnClick();
            }
        }

        if (target is not null && mouse.ScrollDelta != 0f)
            using (CpuProfiler.Scope(target, "OnScroll", "UI")) target.OnScroll(mouse.ScrollDelta);

        // Клавиатура — элементу в фокусе. Игра в этом кадре клавиш уже не увидит.
        if (Focused is not null)
        {
            if (Focused.Canvas != this || !Focused.IsVisibleInHierarchy || !Focused.IsEnabledInHierarchy)
            {
                Focus(null);
            }
            else if (!_game.Keyboard.IsCapturedByUI)
            {
                _game.Keyboard.CaptureForUI();
                using (CpuProfiler.Scope(Focused, "OnKeyboard", "UI")) Focused.OnKeyboard(_keyboard, dt);
            }
        }

        using (CpuProfiler.Scope("UI.UpdateTree")) Root.UpdateTree(dt);

        // Курсор: «рука» над кнопкой, текстовый над полем. Верхний холст решает первым.
        var active = _pressed ?? target;
        if (active is not null || hit is not null)
            _game.UICursorRequest ??= active?.HoverCursor ?? CursorShape.Arrow;
    }

    internal void Draw(SpriteBatch sprites)
    {
        if (!Visible || Root.Children.Count == 0)
            return;
        // Раскладка ещё раз: элементы, добавленные после Update, встанут на место уже в этом кадре.
        using (CpuProfiler.Scope("UI.Layout")) Root.Arrange(new RectF(0f, 0f, _game.ScreenWidth, _game.ScreenHeight));
        sprites.Begin();
        using (CpuProfiler.Scope("UI.DrawTree")) Root.DrawTree(sprites);
        sprites.End();
    }

    /// <summary>Сцена выгружается: сбросить наведение, нажатие и фокус.</summary>
    internal void Shutdown() => ResetInteraction();

    /// <summary>Элемент убрали из дерева: если он (или его потомок) был активен — забыть его.</summary>
    internal void OnDetached(UIElement element)
    {
        if (_hovered is not null && _hovered.IsDescendantOf(element))
            SetHovered(null);
        if (_pressed is not null && _pressed.IsDescendantOf(element))
            SetPressed(null);
        if (Focused is not null && Focused.IsDescendantOf(element))
            Focus(null);
    }

    private void ResetInteraction()
    {
        SetHovered(null);
        SetPressed(null);
        Focus(null);
    }

    private UIElement? FindInteractive(UIElement? hit)
    {
        // Попали в надпись внутри кнопки — значит, в кнопку.
        for (var element = hit; element is not null; element = element.Parent)
        {
            if (element.IsInteractive)
                return element.IsEnabledInHierarchy ? element : null;
        }
        return null;
    }

    private void SetHovered(UIElement? element)
    {
        if (ReferenceEquals(element, _hovered))
            return;
        if (_hovered is not null)
            _hovered.IsHovered = false;
        _hovered = element;
        if (element is not null)
            element.IsHovered = true;
    }

    private void SetPressed(UIElement? element)
    {
        if (_pressed is not null)
            _pressed.IsPressed = false;
        _pressed = element;
        if (element is not null)
            element.IsPressed = true;
    }
}

/// <summary>
/// Клавиатура для элементов интерфейса: видит клавиши, даже когда игра их «не слышит».
/// Нужна, если пишешь свой элемент с вводом (переопредели OnKeyboard).
/// </summary>
public sealed class UIKeyboard
{
    private readonly Game _game;

    internal UIKeyboard(Game game) => _game = game;

    public bool IsDown(Key key) => _game.Keyboard.RawIsDown(key);

    public bool WasPressed(Key key) => _game.Keyboard.RawWasPressed(key);

    /// <summary>Нажата или сработал автоповтор (зажатый Backspace стирает дальше).</summary>
    public bool WasPressedOrRepeated(Key key) => _game.Keyboard.RawWasPressedOrRepeated(key);

    /// <summary>Напечатанные за кадр символы (с учётом раскладки и Shift).</summary>
    public IReadOnlyList<char> TypedCharacters => _game.Keyboard.TypedCharacters;

    public bool Ctrl => IsDown(Key.LeftControl) || IsDown(Key.RightControl);

    public bool Shift => IsDown(Key.LeftShift) || IsDown(Key.RightShift);

    /// <summary>Буфер обмена системы.</summary>
    public string Clipboard
    {
        get => _game.Window.Clipboard;
        set => _game.Window.Clipboard = value;
    }
}
