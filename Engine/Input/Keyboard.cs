namespace Engine.Input;

/// <summary>
/// Состояние клавиатуры.
/// IsDown — клавиша зажата; WasPressed / WasReleased — нажата / отпущена именно в этом кадре.
/// Пока в интерфейсе активно текстовое поле, игра клавиш «не слышит» (IsCapturedByUI):
/// персонаж не бегает, пока игрок печатает.
/// </summary>
public sealed class Keyboard
{
    private const int KeyCount = 512;

    private readonly bool[] _down = new bool[KeyCount];
    private readonly bool[] _pressed = new bool[KeyCount];
    private readonly bool[] _released = new bool[KeyCount];
    private readonly bool[] _repeated = new bool[KeyCount];
    private readonly List<char> _typed = new();

    /// <summary>Печатать в консоль каждое нажатие. Удобно для отладки.</summary>
    public bool DebugLog { get; set; }

    /// <summary>Клавиатура занята интерфейсом (активно текстовое поле): игровые проверки возвращают false.</summary>
    public bool IsCapturedByUI { get; private set; }

    /// <summary>Символы, напечатанные за этот кадр (с учётом раскладки и Shift). Для своих полей ввода.</summary>
    public IReadOnlyList<char> TypedCharacters => _typed;

    public bool IsDown(Key key) => !IsCapturedByUI && RawIsDown(key);

    public bool IsUp(Key key) => !IsDown(key);

    public bool WasPressed(Key key) => !IsCapturedByUI && RawWasPressed(key);

    public bool WasReleased(Key key) => !IsCapturedByUI && InRange(key) && _released[(int)key];

    /// <summary>Нажата в этом кадре или сработал автоповтор (клавиша зажата) — для стрелок в меню, Backspace и т. п.</summary>
    public bool WasPressedOrRepeated(Key key) => !IsCapturedByUI && RawWasPressedOrRepeated(key);

    /// <summary>Ось из пары клавиш: -1, 0 или 1. Например Axis(Key.A, Key.D).</summary>
    public float Axis(Key negative, Key positive) =>
        (IsDown(positive) ? 1f : 0f) - (IsDown(negative) ? 1f : 0f);

    // Для интерфейса: те же проверки, но без учёта захвата.
    internal bool RawIsDown(Key key) => InRange(key) && _down[(int)key];

    internal bool RawWasPressed(Key key) => InRange(key) && _pressed[(int)key];

    internal bool RawWasPressedOrRepeated(Key key) => InRange(key) && (_pressed[(int)key] || _repeated[(int)key]);

    /// <summary>
    /// Интерфейс забирает клавиатуру до конца кадра. Интерфейс обновляется в начале кадра,
    /// поэтому игра в этом же кадре уже видит захват.
    /// </summary>
    internal void CaptureForUI() => IsCapturedByUI = true;

    /// <summary>Событие от окна. Коды клавиш совпадают с GLFW (и с GlfwKey в BRUTAL).</summary>
    internal void OnKey(int code, bool pressed)
    {
        if (DebugLog && pressed)
            Console.WriteLine($"[Input] {(Key)code} ({code})");

        if (code < 0 || code >= KeyCount)
            return;

        if (pressed)
        {
            if (!_down[code])
                _pressed[code] = true;
            _down[code] = true;
        }
        else
        {
            if (_down[code])
                _released[code] = true;
            _down[code] = false;
        }
    }

    internal void OnKeyRepeat(int code)
    {
        if (code >= 0 && code < KeyCount)
            _repeated[code] = true;
    }

    internal void OnChar(uint codepoint)
    {
        if (codepoint < 0x20 || (codepoint >= 0x7F && codepoint < 0xA0))
            return; // управляющие символы — не текст
        if (codepoint <= 0xFFFF)
        {
            _typed.Add((char)codepoint);
        }
        else if (codepoint <= 0x10FFFF)
        {
            string pair = char.ConvertFromUtf32((int)codepoint);
            _typed.Add(pair[0]);
            _typed.Add(pair[1]);
        }
    }

    /// <summary>Сбрасывает «нажато/отпущено в этом кадре». Вызывается движком в конце кадра.</summary>
    internal void EndFrame()
    {
        Array.Clear(_pressed);
        Array.Clear(_released);
        Array.Clear(_repeated);
        _typed.Clear();
        IsCapturedByUI = false;
    }

    private static bool InRange(Key key) => (uint)key < KeyCount;
}
