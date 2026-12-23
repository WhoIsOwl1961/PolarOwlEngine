using System.Numerics;
using Engine.Graphics;

namespace Engine.UI;

/*
 * Элемент интерфейса: кнопка, панель, надпись и т. д. Элементы вкладываются друг в друга.
 *
 * Положение задаётся относительно родителя:
 * Anchor — точка родителя (0..1), к которой привязан элемент;
 * Pivot — точка самого элемента (0..1), которая к ней прикладывается;
 * Position — сдвиг в пикселях.
 * Примеры: Anchor = Pivot = (0.5, 0.5) — по центру; Anchor = Pivot = (1, 0) — в правом верхнем углу.
 *
 * Size — размер в пикселях экрана игры; 0 по оси — «по содержимому» (текст кнопки, дети панели).
 * Stretch = true — растянуть на всего родителя (с отступом Margin).
 */
public class UIElement
{
    private readonly List<UIElement> _children = new();
    private UICanvas? _rootOf; // только у корня холста

    public string? Name { get; set; }

    /* Сдвиг от точки привязки в пикселях. */
    public Vector2 Position { get; set; }

    /* Размер. 0 по оси — подобрать по содержимому. */
    public Vector2 Size { get; set; }

    /* Точка родителя (0..1), к которой привязан элемент. (0, 0) — левый верхний угол. */
    public Vector2 Anchor { get; set; }

    /* Точка элемента (0..1), которая совмещается с Anchor. */
    public Vector2 Pivot { get; set; }

    /* Растянуть на всего родителя (в StackPanel — на всю ширину или высоту). */
    public bool Stretch { get; set; }

    /* Отступ от краёв родителя при Stretch. */
    public float Margin { get; set; }

    /* Скрытый элемент не рисуется и не получает мышь — вместе с детьми. */
    public bool Visible { get; set; } = true;

    /* Выключенный элемент виден, но не нажимается (кнопка серая) — вместе с детьми. */
    public bool Enabled { get; set; } = true;

    /* Прозрачность 0..1, умножается на прозрачность родителей. Удобно для плавного появления. */
    public float Opacity { get; set; } = 1f;

    /* Перехватывает ли элемент мышь (клик по нему не уходит в игру). У надписей и картинок — нет. */
    public bool BlocksMouse { get; set; } = true;

    /* Любые свои данные. */
    public object? Tag { get; set; }

    public UIElement? Parent { get; private set; }

    public IReadOnlyList<UIElement> Children => _children;

    /* Прямоугольник на экране после раскладки (пересчитывается каждый кадр). */
    public RectF Rect { get; private set; }

    /* Курсор над элементом (только у нажимаемых: кнопок, ползунков, полей). */
    public bool IsHovered { get; internal set; }

    /* Левая кнопка мыши зажата на элементе. */
    public bool IsPressed { get; internal set; }

    /* Элемент получает клавиатуру (активное поле ввода). */
    public bool IsFocused => Canvas is { } canvas && ReferenceEquals(canvas.Focused, this);

    /* Холст, в который добавлен элемент (через родителей), или null. */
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

    /* Тема холста (цвета, шрифт, скругление). */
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

    /* Итоговая прозрачность с учётом родителей. */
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

    /* Добавить дочерний элемент. Возвращает его же: var button = panel.Add(new Button(...)). */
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

    /* Убрать дочерний элемент (сам элемент остаётся, его можно добавить снова). */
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

    /* Убрать всех детей. */
    public void ClearChildren()
    {
        for (int i = _children.Count - 1; i >= 0; i--)
            Remove(_children[i]);
    }

    /* Убрать себя из родителя. */
    public void RemoveFromParent() => Parent?.Remove(this);

    /* Найти потомка по имени (поиск в глубину) или null. */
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

    /* Является ли элемент потомком (или самим) ancestor. */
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

    /* Желаемый размер: Size, а по осям, где Size = 0, — размер содержимого. */
    public Vector2 Measure()
    {
        if (Size.X > 0f && Size.Y > 0f)
            return Size;
        Vector2 content = MeasureContent();
        return new Vector2(Size.X > 0f ? Size.X : content.X, Size.Y > 0f ? Size.Y : content.Y);
    }

    /* Размер содержимого (для Size = 0). Переопредели в своём элементе. */
    protected virtual Vector2 MeasureContent() => Vector2.Zero;

    /* Где окажется элемент внутри области родителя (по Anchor, Pivot, Position или Stretch). */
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

    /* Поставить элемент в прямоугольник и разложить его детей. Вызывается раскладкой родителя. */
    public void Arrange(RectF rect)
    {
        Rect = rect;
        ArrangeChildren(GetContentRect(rect));
    }

    /* Область для детей (у панели — без внутренних отступов). */
    protected virtual RectF GetContentRect(RectF rect) => rect;

    /* Разложить детей. По умолчанию каждый ставится сам по своим Anchor/Pivot/Position. */
    protected virtual void ArrangeChildren(RectF content)
    {
        foreach (var child in _children)
        {
            if (child.Visible)
                child.Arrange(child.PlaceIn(content));
        }
    }

    // ---------- Мышь и клавиатура ----------

    /* Самый верхний элемент под точкой, который перехватывает мышь. */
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

    /* Участвует ли элемент в поиске «что под курсором». */
    protected virtual bool IsHitTestVisible => BlocksMouse;

    /* Реагирует на мышь (наведение, нажатие). У кнопок, ползунков, переключателей, полей — да. */
    protected internal virtual bool IsInteractive => false;

    /* Может получать клавиатуру после клика (поле ввода). */
    protected internal virtual bool IsFocusable => false;

    /* Курсор над элементом. */
    protected internal virtual CursorShape HoverCursor => CursorShape.Arrow;

    /* Левая кнопка нажата над элементом. */
    protected internal virtual void OnMouseDown(Vector2 position) { }

    /* Кнопка зажата (каждый кадр, в том числе когда курсор ушёл за элемент). */
    protected internal virtual void OnMouseDrag(Vector2 position) { }

    /* Клик: нажали и отпустили над этим же элементом. */
    protected internal virtual void OnClick() { }

    /* Прокрутка колеса над элементом. */
    protected internal virtual void OnScroll(float delta) { }

    protected internal virtual void OnFocusGained() { }

    protected internal virtual void OnFocusLost() { }

    /* Клавиатура для элемента в фокусе (каждый кадр, пока он в фокусе). */
    protected internal virtual void OnKeyboard(UIKeyboard keyboard, float dt) { }

    /* Каждый кадр, пока элемент видим (анимации). */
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

    /* Нарисовать сам элемент (дети рисуются после него, поверх). */
    protected virtual void Draw(SpriteBatch sprites) { }

    internal void DrawTree(SpriteBatch sprites)
    {
        if (!Visible)
            return;
        Draw(sprites);
        for (int i = 0; i < _children.Count; i++)
            _children[i].DrawTree(sprites);
    }

    /* Шрифт: свой, если задан, иначе шрифт темы холста. */
    protected Font ResolveFont(Font? custom) =>
        custom ?? Canvas?.Font ?? throw new InvalidOperationException(
            "Элемент ещё не добавлен в интерфейс (Game.UI или Scene.UI) — шрифт неизвестен.");

    /* Цвет с учётом прозрачности элемента и родителей. */
    protected Color Fade(Color color) => color.WithAlpha(color.A * EffectiveOpacity);

    /* Прямоугольник со скруглёнными углами (radius = 0 — обычный). */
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

    /* Круг (через скруглённый квадрат). */
    protected void DrawCircle(SpriteBatch sprites, Vector2 center, float radius, Color color) =>
        DrawRounded(sprites, new RectF(center.X - radius, center.Y - radius, radius * 2f, radius * 2f), color, radius);

    /* Звук нажатия из темы (Theme.ClickSound), если он задан. */
    protected void PlayClickSound()
    {
        var theme = Theme;
        if (theme.ClickSound is { } sound && Canvas is { } canvas)
            canvas.Game.Audio.Play(sound, theme.ClickVolume);
    }

    /* Светлее на amount (0..1). */
    protected static Color Lighten(Color color, float amount) =>
        Color.Lerp(color, Color.White.WithAlpha(color.A), amount);

    /* Темнее на amount (0..1). */
    protected static Color Darken(Color color, float amount) =>
        Color.Lerp(color, Color.Black.WithAlpha(color.A), amount);

    /* Округлить до пикселя, чтобы текст не размывался. */
    protected static Vector2 Snap(Vector2 position) => new(MathF.Round(position.X), MathF.Round(position.Y));
}
