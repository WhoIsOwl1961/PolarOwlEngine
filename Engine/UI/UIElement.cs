using System.Numerics;
using Engine.Graphics;

namespace Engine.UI;

/// <summary>
/// Элемент интерфейса: кнопка, панель, надпись и т. д. Элементы вкладываются друг в друга.
///
/// Положение задаётся относительно родителя:
/// Anchor — точка родителя (0..1), к которой привязан элемент;
/// Pivot — точка самого элемента (0..1), которая к ней прикладывается;
/// Position — сдвиг в пикселях.
/// Примеры: Anchor = Pivot = (0.5, 0.5) — по центру; Anchor = Pivot = (1, 0) — в правом верхнем углу.
///
/// Size — размер в пикселях экрана игры; 0 по оси — «по содержимому» (текст кнопки, дети панели).
/// Stretch = true — растянуть на всего родителя (с отступом Margin).
/// </summary>
public class UIElement
{
    private readonly List<UIElement> _children = new();
    private UICanvas? _rootOf; // только у корня холста

    public string? Name { get; set; }

    /// <summary>Сдвиг от точки привязки в пикселях.</summary>
    public Vector2 Position { get; set; }

    /// <summary>Размер. 0 по оси — подобрать по содержимому.</summary>
    public Vector2 Size { get; set; }

    /// <summary>Точка родителя (0..1), к которой привязан элемент. (0, 0) — левый верхний угол.</summary>
    public Vector2 Anchor { get; set; }

    /// <summary>Точка элемента (0..1), которая совмещается с Anchor.</summary>
    public Vector2 Pivot { get; set; }

    /// <summary>Растянуть на всего родителя (в StackPanel — на всю ширину или высоту).</summary>
    public bool Stretch { get; set; }

    /// <summary>Отступ от краёв родителя при Stretch.</summary>
    public float Margin { get; set; }

    /// <summary>Скрытый элемент не рисуется и не получает мышь — вместе с детьми.</summary>
    public bool Visible { get; set; } = true;

    /// <summary>Выключенный элемент виден, но не нажимается (кнопка серая) — вместе с детьми.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Прозрачность 0..1, умножается на прозрачность родителей. Удобно для плавного появления.</summary>
    public float Opacity { get; set; } = 1f;

    /// <summary>Перехватывает ли элемент мышь (клик по нему не уходит в игру). У надписей и картинок — нет.</summary>
    public bool BlocksMouse { get; set; } = true;

    /// <summary>Любые свои данные.</summary>
    public object? Tag { get; set; }

    public UIElement? Parent { get; private set; }

    public IReadOnlyList<UIElement> Children => _children;

    /// <summary>Прямоугольник на экране после раскладки (пересчитывается каждый кадр).</summary>
    public RectF Rect { get; private set; }

    /// <summary>Курсор над элементом (только у нажимаемых: кнопок, ползунков, полей).</summary>
    public bool IsHovered { get; internal set; }

    /// <summary>Левая кнопка мыши зажата на элементе.</summary>
    public bool IsPressed { get; internal set; }

    /// <summary>Элемент получает клавиатуру (активное поле ввода).</summary>
    public bool IsFocused => Canvas is { } canvas && ReferenceEquals(canvas.Focused, this);

    /// <summary>Холст, в который добавлен элемент (через родителей), или null.</summary>
    public UICanvas? Canvas
    {
        get
        {
            var element = this;
            while (element.Parent is not null)
                element = element.Parent;
            return element._rootOf;
        }
    }

    /// <summary>Тема холста (цвета, шрифт, скругление).</summary>
    public UITheme Theme => Canvas?.Theme ?? UITheme.Default;

    public bool IsEnabledInHierarchy
    {
        get
        {
            for (var element = this; element is not null; element = element.Parent)
            {
                if (!element.Enabled)
                    return false;
            }
            return true;
        }
    }

    public bool IsVisibleInHierarchy
    {
        get
        {
            for (var element = this; element is not null; element = element.Parent)
            {
                if (!element.Visible)
                    return false;
            }
            return true;
        }
    }

    /// <summary>Итоговая прозрачность с учётом родителей.</summary>
    protected float EffectiveOpacity
    {
        get
        {
            float opacity = 1f;
            for (var element = this; element is not null; element = element.Parent)
                opacity *= element.Opacity;
            return opacity;
        }
    }

    // ---------- Дерево ----------

    /// <summary>Добавить дочерний элемент. Возвращает его же: var button = panel.Add(new Button(...)).</summary>
    public T Add<T>(T child) where T : UIElement
    {
        ArgumentNullException.ThrowIfNull(child);
        for (var element = this; element is not null; element = element.Parent)
        {
            if (ReferenceEquals(element, child))
                throw new InvalidOperationException("Нельзя добавить элемент в самого себя или в своего потомка.");
        }
        if (child._rootOf is not null)
            throw new InvalidOperationException("Корень холста нельзя добавить в другой элемент.");

        child.Parent?.Remove(child);
        child.Parent = this;
        _children.Add(child);
        return child;
    }

    /// <summary>Убрать дочерний элемент (сам элемент остаётся, его можно добавить снова).</summary>
    public bool Remove(UIElement child)
    {
        if (child is null || !ReferenceEquals(child.Parent, this))
            return false;
        var canvas = Canvas;
        _children.Remove(child);
        child.Parent = null;
        canvas?.OnDetached(child);
        return true;
    }

    /// <summary>Убрать всех детей.</summary>
    public void ClearChildren()
    {
        for (int i = _children.Count - 1; i >= 0; i--)
            Remove(_children[i]);
    }

    /// <summary>Убрать себя из родителя.</summary>
    public void RemoveFromParent() => Parent?.Remove(this);

    /// <summary>Найти потомка по имени (поиск в глубину) или null.</summary>
    public UIElement? FindByName(string name)
    {
        foreach (var child in _children)
        {
            if (child.Name == name)
                return child;
            var found = child.FindByName(name);
            if (found is not null)
                return found;
        }
        return null;
    }

    /// <summary>Является ли элемент потомком (или самим) ancestor.</summary>
    public bool IsDescendantOf(UIElement ancestor)
    {
        for (var element = this; element is not null; element = element.Parent)
        {
            if (ReferenceEquals(element, ancestor))
                return true;
        }
        return false;
    }

    internal void MakeRoot(UICanvas canvas) => _rootOf = canvas;

    // ---------- Раскладка ----------

    /// <summary>Желаемый размер: Size, а по осям, где Size = 0, — размер содержимого.</summary>
    public Vector2 Measure()
    {
        if (Size.X > 0f && Size.Y > 0f)
            return Size;
        Vector2 content = MeasureContent();
        return new Vector2(Size.X > 0f ? Size.X : content.X, Size.Y > 0f ? Size.Y : content.Y);
    }

    /// <summary>Размер содержимого (для Size = 0). Переопредели в своём элементе.</summary>
    protected virtual Vector2 MeasureContent() => Vector2.Zero;

    /// <summary>Где окажется элемент внутри области родителя (по Anchor, Pivot, Position или Stretch).</summary>
    public RectF PlaceIn(RectF area)
    {
        if (Stretch)
        {
            return new RectF(area.X + Margin, area.Y + Margin,
                MathF.Max(0f, area.Width - Margin * 2f), MathF.Max(0f, area.Height - Margin * 2f));
        }

        Vector2 size = Measure();
        float x = area.X + area.Width * Anchor.X + Position.X - size.X * Pivot.X;
        float y = area.Y + area.Height * Anchor.Y + Position.Y - size.Y * Pivot.Y;
        return new RectF(x, y, size.X, size.Y);
    }

    /// <summary>Поставить элемент в прямоугольник и разложить его детей. Вызывается раскладкой родителя.</summary>
    public void Arrange(RectF rect)
    {
        Rect = rect;
        ArrangeChildren(GetContentRect(rect));
    }

    /// <summary>Область для детей (у панели — без внутренних отступов).</summary>
    protected virtual RectF GetContentRect(RectF rect) => rect;

    /// <summary>Разложить детей. По умолчанию каждый ставится сам по своим Anchor/Pivot/Position.</summary>
    protected virtual void ArrangeChildren(RectF content)
    {
        foreach (var child in _children)
        {
            if (child.Visible)
                child.Arrange(child.PlaceIn(content));
        }
    }

    // ---------- Мышь и клавиатура ----------

    /// <summary>Самый верхний элемент под точкой, который перехватывает мышь.</summary>
    internal UIElement? HitTest(Vector2 point)
    {
        if (!Visible)
            return null;
        for (int i = _children.Count - 1; i >= 0; i--)
        {
            var hit = _children[i].HitTest(point);
            if (hit is not null)
                return hit;
        }
        return IsHitTestVisible && Rect.Contains(point) ? this : null;
    }

    /// <summary>Участвует ли элемент в поиске «что под курсором».</summary>
    protected virtual bool IsHitTestVisible => BlocksMouse;

    /// <summary>Реагирует на мышь (наведение, нажатие). У кнопок, ползунков, переключателей, полей — да.</summary>
    protected internal virtual bool IsInteractive => false;

    /// <summary>Может получать клавиатуру после клика (поле ввода).</summary>
    protected internal virtual bool IsFocusable => false;

    /// <summary>Курсор над элементом.</summary>
    protected internal virtual CursorShape HoverCursor => CursorShape.Arrow;

    /// <summary>Левая кнопка нажата над элементом.</summary>
    protected internal virtual void OnMouseDown(Vector2 position) { }

    /// <summary>Кнопка зажата (каждый кадр, в том числе когда курсор ушёл за элемент).</summary>
    protected internal virtual void OnMouseDrag(Vector2 position) { }

    /// <summary>Клик: нажали и отпустили над этим же элементом.</summary>
    protected internal virtual void OnClick() { }

    /// <summary>Прокрутка колеса над элементом.</summary>
    protected internal virtual void OnScroll(float delta) { }

    protected internal virtual void OnFocusGained() { }

    protected internal virtual void OnFocusLost() { }

    /// <summary>Клавиатура для элемента в фокусе (каждый кадр, пока он в фокусе).</summary>
    protected internal virtual void OnKeyboard(UIKeyboard keyboard, float dt) { }

    /// <summary>Каждый кадр, пока элемент видим (анимации).</summary>
    protected internal virtual void OnUpdate(float dt) { }

    internal void UpdateTree(float dt)
    {
        if (!Visible)
            return;
        OnUpdate(dt);
        // По индексу: обработчики могут менять список детей.
        for (int i = 0; i < _children.Count; i++)
            _children[i].UpdateTree(dt);
    }

    // ---------- Отрисовка ----------

    /// <summary>Нарисовать сам элемент (дети рисуются после него, поверх).</summary>
    protected virtual void Draw(SpriteBatch sprites) { }

    internal void DrawTree(SpriteBatch sprites)
    {
        if (!Visible)
            return;
        Draw(sprites);
        for (int i = 0; i < _children.Count; i++)
            _children[i].DrawTree(sprites);
    }

    /// <summary>Шрифт: свой, если задан, иначе шрифт темы холста.</summary>
    protected Font ResolveFont(Font? custom) =>
        custom ?? Canvas?.Font ?? throw new InvalidOperationException(
            "Элемент ещё не добавлен в интерфейс (Game.UI или Scene.UI) — шрифт неизвестен.");

    /// <summary>Цвет с учётом прозрачности элемента и родителей.</summary>
    protected Color Fade(Color color) => color.WithAlpha(color.A * EffectiveOpacity);

    /// <summary>Прямоугольник со скруглёнными углами (radius = 0 — обычный).</summary>
    protected void DrawRounded(SpriteBatch sprites, RectF rect, Color color, float radius)
    {
        color = Fade(color);
        if (color.A <= 0f || rect.Width <= 0f || rect.Height <= 0f)
            return;
        int r = (int)MathF.Round(MathF.Min(radius, MathF.Min(rect.Width, rect.Height) / 2f));
        if (r <= 0 || Canvas is not { } canvas)
        {
            sprites.DrawRect(rect, color);
            return;
        }
        sprites.DrawNineSlice(canvas.Game.Content.GetRoundedRect(r), rect, r, color);
    }

    /// <summary>Круг (через скруглённый квадрат).</summary>
    protected void DrawCircle(SpriteBatch sprites, Vector2 center, float radius, Color color) =>
        DrawRounded(sprites, new RectF(center.X - radius, center.Y - radius, radius * 2f, radius * 2f), color, radius);

    /// <summary>Звук нажатия из темы (Theme.ClickSound), если он задан.</summary>
    protected void PlayClickSound()
    {
        var theme = Theme;
        if (theme.ClickSound is { } sound && Canvas is { } canvas)
            canvas.Game.Audio.Play(sound, theme.ClickVolume);
    }

    /// <summary>Светлее на amount (0..1).</summary>
    protected static Color Lighten(Color color, float amount) =>
        Color.Lerp(color, Color.White.WithAlpha(color.A), amount);

    /// <summary>Темнее на amount (0..1).</summary>
    protected static Color Darken(Color color, float amount) =>
        Color.Lerp(color, Color.Black.WithAlpha(color.A), amount);

    /// <summary>Округлить до пикселя, чтобы текст не размывался.</summary>
    protected static Vector2 Snap(Vector2 position) => new(MathF.Round(position.X), MathF.Round(position.Y));
}
