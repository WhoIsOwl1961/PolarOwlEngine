namespace Engine.Input;

/// <summary>
/// Состояние клавиатуры.
/// IsDown — клавиша зажата; WasPressed / WasReleased — нажата / отпущена именно в этом кадре.
/// </summary>
public sealed class Keyboard
{
    private const int KeyCount = 512;

    // Коды действий GLFW. 2 (GLFW_REPEAT, автоповтор) состояние не меняет.
    private const int ActionRelease = 0;
    private const int ActionPress = 1;

    private readonly bool[] _down = new bool[KeyCount];
    private readonly bool[] _pressed = new bool[KeyCount];
    private readonly bool[] _released = new bool[KeyCount];

    /// <summary>Печатать в консоль каждое нажатие: имя клавиши в BRUTAL и её код. Удобно для отладки.</summary>
    public bool DebugLog { get; set; }

    public bool IsDown(Key key) => InRange(key) && _down[(int)key];

    public bool IsUp(Key key) => !IsDown(key);

    public bool WasPressed(Key key) => InRange(key) && _pressed[(int)key];

    public bool WasReleased(Key key) => InRange(key) && _released[(int)key];

    /// <summary>Ось из пары клавиш: -1, 0 или 1. Например Axis(Key.A, Key.D).</summary>
    public float Axis(Key negative, Key positive) =>
        (IsDown(positive) ? 1f : 0f) - (IsDown(negative) ? 1f : 0f);

    /// <summary>
    /// Событие от окна. Клавиша и действие приходят типами BRUTAL; переводим их в числа,
    /// чтобы движок не зависел от названий этих типов.
    /// </summary>
    internal void OnRawKeyEvent(object key, object action)
    {
        int code = ToInt(key);
        int act = ToInt(action);

        if (DebugLog && act == ActionPress)
            Console.WriteLine($"[Input] {key} -> код {code}");

        if (code < 0 || code >= KeyCount)
            return;

        if (act == ActionPress)
        {
            if (!_down[code])
                _pressed[code] = true;
            _down[code] = true;
        }
        else if (act == ActionRelease)
        {
            if (_down[code])
                _released[code] = true;
            _down[code] = false;
        }
    }

    /// <summary>Сбрасывает «нажато/отпущено в этом кадре». Вызывается движком в конце кадра.</summary>
    internal void EndFrame()
    {
        Array.Clear(_pressed);
        Array.Clear(_released);
    }

    private static bool InRange(Key key) => (uint)key < KeyCount;

    private static int ToInt(object value) => value is IConvertible convertible ? convertible.ToInt32(null) : -1;
}
