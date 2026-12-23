using System.Numerics;
using Engine.Graphics;

namespace Engine.Input;

public enum MouseButton
{
    Left = 0,
    Right = 1,
    Middle = 2,
}

/*
 * Состояние мыши. Позиция — в координатах игры (виртуальное разрешение),
 * поэтому не зависит от размера окна и полноэкранного режима.
 */
public sealed class Mouse
{
    private const int ButtonCount = 8;

    private readonly bool[] _down = new bool[ButtonCount];
    private readonly bool[] _pressed = new bool[ButtonCount];
    private readonly bool[] _released = new bool[ButtonCount];
    private float _scrollAccumulator;
    private bool _hasPosition;

    /* Позиция курсора в координатах экрана игры (0..ScreenWidth, 0..ScreenHeight). */
    public Vector2 Position { get; private set; }

    /* Насколько курсор сдвинулся за кадр. */
    public Vector2 Delta { get; private set; }

    /* Прокрутка колеса за кадр: больше нуля — от себя (вверх), меньше — на себя. */
    public float ScrollDelta { get; private set; }

    /* Курсор внутри игровой области (не на полосах по краям и не за окном). */
    public bool IsInsideScreen { get; private set; }

    /*
     * Курсор над элементом интерфейса. Проверяй перед игровыми кликами,
     * чтобы нажатие на кнопку не стреляло и не ставило объекты в мире.
     */
    public bool IsOverUI { get; private set; }

    internal Vector2 ScreenSize { get; set; }

    /* Интерфейс забрал мышь (верхний слой интерфейса проверяется первым). */
    internal void MarkOverUI() => IsOverUI = true;

    public bool IsDown(MouseButton button) => InRange(button) && _down[(int)button];

    public bool WasPressed(MouseButton button) => InRange(button) && _pressed[(int)button];

    public bool WasReleased(MouseButton button) => InRange(button) && _released[(int)button];

    /* Позиция курсора в мире с учётом камеры. */
    public Vector2 GetWorldPosition(Camera2D camera) =>
        camera.ScreenToWorld(Position, (int)ScreenSize.X, (int)ScreenSize.Y);

    internal void OnButton(int button, bool pressed)
    {
        if (button < 0 || button >= ButtonCount)
            return;

        if (pressed)
        {
            if (!_down[button])
                _pressed[button] = true;
            _down[button] = true;
        }
        else
        {
            if (_down[button])
                _released[button] = true;
            _down[button] = false;
        }
    }

    internal void OnScroll(float amount) => _scrollAccumulator += amount;

    internal void SetPosition(Vector2 position)
    {
        Delta = _hasPosition ? position - Position : Vector2.Zero;
        Position = position;
        _hasPosition = true;
        IsInsideScreen = position.X >= 0f && position.Y >= 0f && position.X < ScreenSize.X && position.Y < ScreenSize.Y;
    }

    /* Вызывается движком после обработки событий окна. */
    internal void BeginFrame()
    {
        ScrollDelta = _scrollAccumulator;
        _scrollAccumulator = 0f;
        // Интерфейс обновляется в начале кадра, раньше игры, и заново решает, над ним ли курсор.
        IsOverUI = false;
    }

    /* Сбрасывает «нажато/отпущено в этом кадре». Вызывается движком в конце кадра. */
    internal void EndFrame()
    {
        Array.Clear(_pressed);
        Array.Clear(_released);
    }

    private static bool InRange(MouseButton button) => (uint)button < ButtonCount;
}
