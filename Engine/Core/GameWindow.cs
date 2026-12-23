using Brutal.GlfwApi;
using Brutal.Numerics;

namespace Engine;

/* Вид курсора мыши. */
public enum CursorShape
{
    Arrow,
    Hand,
    IBeam,
    Crosshair,
    ResizeHorizontal,
    ResizeVertical,
    NotAllowed,
}

/*
 * Окно игры: заголовок, размер, полноэкранный режим, курсор, буфер обмена.
 * Обёртка над GlfwWindow из BRUTAL, чтобы игры не зависели от GLFW напрямую.
 */
public sealed class GameWindow
{
    private readonly GlfwWindow _window;
    private readonly Dictionary<CursorShape, GlfwCursor> _cursors = new();
    private CursorShape _cursor = CursorShape.Arrow;
    private CursorShape? _uiCursor;
    private CursorShape? _applied = CursorShape.Arrow;
    private int2 _windowedPosition;
    private int2 _windowedSize;
    private bool _vsync;

    internal GameWindow(GlfwWindow window)
    {
        _window = window;
        _windowedPosition = window.Position;
        _windowedSize = window.Size;
    }

    internal GlfwWindow Native => _window;

    public string Title
    {
        get => _window.Title;
        set => _window.Title = value;
    }

    /* Ширина окна в пикселях экрана (не путать с виртуальным разрешением игры). */
    public int Width => _window.FramebufferSize.X;

    /* Высота окна в пикселях экрана. */
    public int Height => _window.FramebufferSize.Y;

    public bool IsFullscreen => _window.IsFullscreen;

    /*
     * Вертикальная синхронизация: FPS не выше частоты монитора, без разрывов картинки.
     * Выключи, чтобы увидеть, сколько кадров движок выдаёт на самом деле.
     */
    public bool VSync
    {
        get => _vsync;
        set
        {
            _vsync = value;
            Glfw.SwapInterval(value ? 1 : 0);
        }
    }

    public bool IsFocused => _window.IsFocused;

    public bool IsMinimized => _window.IsIconified;

    /* Включить или выключить полноэкранный режим (на основном мониторе, в его родном разрешении). */
    public void SetFullscreen(bool fullscreen)
    {
        if (fullscreen == _window.IsFullscreen)
            return;

        if (fullscreen)
        {
            // Запоминаем, где было окно, чтобы вернуть его на место.
            _windowedPosition = _window.Position;
            _windowedSize = _window.Size;

            var monitor = Glfw.PrimaryMonitor;
            if (monitor.IsNull())
                return;
            var mode = monitor.VideoMode;
            _window.SetFullscreen(monitor, new int2(mode.Width, mode.Height), mode.RefreshRate);
        }
        else
        {
            _window.SetWindowed(_windowedPosition, _windowedSize);
        }
    }

    public void ToggleFullscreen() => SetFullscreen(!IsFullscreen);

    /*
     * Вид курсора, который выбрала игра (например, прицел). Над кнопками и полями интерфейс
     * временно показывает свой («рука», текстовый курсор), а потом возвращает этот.
     */
    public CursorShape Cursor
    {
        get => _cursor;
        set
        {
            _cursor = value;
            ApplyCursor();
        }
    }

    /* Курсор от интерфейса на этот кадр (null — интерфейс курсором не управляет). */
    internal void SetUICursor(CursorShape? shape)
    {
        _uiCursor = shape;
        ApplyCursor();
    }

    /* Значок окна (заголовок и панель задач) из PNG-файла. */
    public unsafe void SetIcon(string pngPath)
    {
        byte[] rgba = Graphics.Texture.LoadRgba(pngPath, out int width, out int height);
        fixed (byte* pixels = rgba)
            _window.SetIcon(1, new GlfwImage { Width = width, Height = height, Pixels = pixels }); // GLFW копирует пиксели сразу
    }

    /* Курсор мог поменять кто-то ещё (редактор) — поставить свой заново. */
    internal void RefreshCursor()
    {
        _applied = null;
        ApplyCursor();
    }

    private void ApplyCursor()
    {
        CursorShape shape = _uiCursor ?? _cursor;
        if (shape == _applied)
            return;
        _applied = shape;
        if (!_cursors.TryGetValue(shape, out var cursor))
        {
            cursor = Glfw.CreateCursor(ToGlfw(shape));
            _cursors[shape] = cursor;
        }
        _window.SetCursor(cursor);
    }

    /* Текст в буфере обмена системы. */
    public string Clipboard
    {
        get => Glfw.Clipboard ?? "";
        set => Glfw.SetClipboard(value);
    }

    private static GlfwStandardCursor ToGlfw(CursorShape shape) => shape switch
    {
        CursorShape.Hand => GlfwStandardCursor.PointingHand,
        CursorShape.IBeam => GlfwStandardCursor.IBeam,
        CursorShape.Crosshair => GlfwStandardCursor.Crosshair,
        CursorShape.ResizeHorizontal => GlfwStandardCursor.ResizeEw,
        CursorShape.ResizeVertical => GlfwStandardCursor.ResizeNs,
        CursorShape.NotAllowed => GlfwStandardCursor.NotAllowed,
        _ => GlfwStandardCursor.Arrow,
    };

    /* Закрыть окно (игра завершится после текущего кадра). */
    public void Close() => _window.ShouldClose = true;
}
