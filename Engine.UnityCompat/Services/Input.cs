using System;
using System.Collections.Generic;
using Engine.Input;
using NVector2 = System.Numerics.Vector2;

namespace UnityEngine;

/// <summary>Клавиши как в Unity (те же числовые значения).</summary>
public enum KeyCode
{
    None = 0,
    Backspace = 8,
    Tab = 9,
    Clear = 12,
    Return = 13,
    Pause = 19,
    Escape = 27,
    Space = 32,
    Quote = 39,
    Comma = 44,
    Minus = 45,
    Period = 46,
    Slash = 47,
    Alpha0 = 48, Alpha1 = 49, Alpha2 = 50, Alpha3 = 51, Alpha4 = 52,
    Alpha5 = 53, Alpha6 = 54, Alpha7 = 55, Alpha8 = 56, Alpha9 = 57,
    Semicolon = 59,
    Equals = 61,
    LeftBracket = 91,
    Backslash = 92,
    RightBracket = 93,
    BackQuote = 96,
    A = 97, B = 98, C = 99, D = 100, E = 101, F = 102, G = 103, H = 104, I = 105, J = 106, K = 107, L = 108, M = 109,
    N = 110, O = 111, P = 112, Q = 113, R = 114, S = 115, T = 116, U = 117, V = 118, W = 119, X = 120, Y = 121, Z = 122,
    Delete = 127,
    Keypad0 = 256, Keypad1 = 257, Keypad2 = 258, Keypad3 = 259, Keypad4 = 260,
    Keypad5 = 261, Keypad6 = 262, Keypad7 = 263, Keypad8 = 264, Keypad9 = 265,
    KeypadPeriod = 266,
    KeypadDivide = 267,
    KeypadMultiply = 268,
    KeypadMinus = 269,
    KeypadPlus = 270,
    KeypadEnter = 271,
    KeypadEquals = 272,
    UpArrow = 273,
    DownArrow = 274,
    RightArrow = 275,
    LeftArrow = 276,
    Insert = 277,
    Home = 278,
    End = 279,
    PageUp = 280,
    PageDown = 281,
    F1 = 282, F2 = 283, F3 = 284, F4 = 285, F5 = 286, F6 = 287, F7 = 288, F8 = 289,
    F9 = 290, F10 = 291, F11 = 292, F12 = 293, F13 = 294, F14 = 295, F15 = 296,
    Numlock = 300,
    CapsLock = 301,
    ScrollLock = 302,
    RightShift = 303,
    LeftShift = 304,
    RightControl = 305,
    LeftControl = 306,
    RightAlt = 307,
    LeftAlt = 308,
    RightCommand = 309,
    RightApple = 309,
    RightMeta = 309,
    LeftCommand = 310,
    LeftApple = 310,
    LeftMeta = 310,
    LeftWindows = 311,
    RightWindows = 312,
    AltGr = 313,
    Help = 315,
    Print = 316,
    SysReq = 317,
    Break = 318,
    Menu = 319,
    Mouse0 = 323,
    Mouse1 = 324,
    Mouse2 = 325,
    Mouse3 = 326,
    Mouse4 = 327,
    Mouse5 = 328,
    Mouse6 = 329,
}

/// <summary>
/// Ввод как в Unity (старый Input Manager). Координаты мыши — экранные пиксели игры,
/// (0,0) в левом нижнем углу, Y вверх. Мышь в мире: Input.mouseWorldPosition
/// или Camera.main.ScreenToWorldPoint(Input.mousePosition).
/// </summary>
public static class Input
{
    private static readonly Dictionary<string, KeyCode> s_names = BuildNames();

    private static Keyboard Keyboard => UnityRuntime.Game?.Keyboard;

    private static Mouse Mouse => UnityRuntime.Game?.Mouse;

    // ---------- Клавиатура ----------

    public static bool GetKey(KeyCode key) => Check(key, held: true, pressed: false, released: false);

    public static bool GetKeyDown(KeyCode key) => Check(key, held: false, pressed: true, released: false);

    public static bool GetKeyUp(KeyCode key) => Check(key, held: false, pressed: false, released: true);

    public static bool GetKey(string name) => GetKey(ParseKey(name));

    public static bool GetKeyDown(string name) => GetKeyDown(ParseKey(name));

    public static bool GetKeyUp(string name) => GetKeyUp(ParseKey(name));

    /// <summary>Нажата ли хоть одна клавиша или кнопка мыши.</summary>
    public static bool anyKey => AnyKey(held: true);

    /// <summary>Нажата ли в этом кадре хоть одна клавиша или кнопка мыши.</summary>
    public static bool anyKeyDown => AnyKey(held: false);

    // ---------- Оси и кнопки Input Manager ----------

    /// <summary>
    /// Ось: "Horizontal" (A/D, ←/→), "Vertical" (S/W, ↓/↑), "Mouse X", "Mouse Y", "Mouse ScrollWheel".
    /// Без сглаживания — как GetAxisRaw.
    /// </summary>
    public static float GetAxis(string axisName) => GetAxisRaw(axisName);

    public static float GetAxisRaw(string axisName)
    {
        var keyboard = Keyboard;
        var mouse = Mouse;
        switch (axisName)
        {
            case "Horizontal":
                return keyboard is null ? 0f : Axis(keyboard, Key.A, Key.Left, Key.D, Key.Right);
            case "Vertical":
                return keyboard is null ? 0f : Axis(keyboard, Key.S, Key.Down, Key.W, Key.Up);
            case "Mouse X":
                return mouse is null ? 0f : mouse.Delta.X * 0.1f;
            case "Mouse Y":
                return mouse is null ? 0f : -mouse.Delta.Y * 0.1f;
            case "Mouse ScrollWheel":
                return mouse is null ? 0f : mouse.ScrollDelta * 0.1f;
            default:
                return 0f;
        }
    }

    /// <summary>Кнопки: "Fire1" (Ctrl / ЛКМ), "Fire2" (Alt / ПКМ), "Fire3" (Shift / СКМ), "Jump", "Submit", "Cancel".</summary>
    public static bool GetButton(string buttonName) => Button(buttonName, held: true, pressed: false, released: false);

    public static bool GetButtonDown(string buttonName) => Button(buttonName, held: false, pressed: true, released: false);

    public static bool GetButtonUp(string buttonName) => Button(buttonName, held: false, pressed: false, released: true);

    public static void ResetInputAxes()
    {
    }

    // ---------- Мышь ----------

    /// <summary>Курсор в пикселях экрана игры: (0,0) — левый нижний угол, Y вверх.</summary>
    public static Vector3 mousePosition
    {
        get
        {
            var mouse = Mouse;
            if (mouse is null)
                return Vector3.zero;
            return new Vector3(mouse.Position.X, Screen.height - mouse.Position.Y, 0f);
        }
    }

    /// <summary>Курсор в координатах мира Unity (Y вверх, единицы сцены) — через главную камеру.</summary>
    public static Vector2 mouseWorldPosition => UnityRuntime.MouseWorld();

    /// <summary>Прокрутка колеса за кадр (y — вверх/вниз).</summary>
    public static Vector2 mouseScrollDelta => new(0f, Mouse?.ScrollDelta ?? 0f);

    public static bool mousePresent => true;

    public static bool touchSupported => false;

    public static int touchCount => 0;

    /// <summary>Кнопка мыши зажата: 0 — левая, 1 — правая, 2 — средняя.</summary>
    public static bool GetMouseButton(int button) => Mouse is { } m && InRange(button) && m.IsDown((MouseButton)button);

    public static bool GetMouseButtonDown(int button) => Mouse is { } m && InRange(button) && m.WasPressed((MouseButton)button);

    public static bool GetMouseButtonUp(int button) => Mouse is { } m && InRange(button) && m.WasReleased((MouseButton)button);

    // ---------- Внутреннее ----------

    private static bool InRange(int button) => button is >= 0 and <= 2;

    private static float Axis(Keyboard keyboard, Key negative, Key negativeAlt, Key positive, Key positiveAlt)
    {
        float value = 0f;
        if (keyboard.IsDown(negative) || keyboard.IsDown(negativeAlt))
            value -= 1f;
        if (keyboard.IsDown(positive) || keyboard.IsDown(positiveAlt))
            value += 1f;
        return value;
    }

    private static bool Button(string name, bool held, bool pressed, bool released)
    {
        bool Any(params KeyCode[] keys)
        {
            foreach (var key in keys)
            {
                if (Check(key, held, pressed, released))
                    return true;
            }
            return false;
        }

        return name switch
        {
            "Fire1" => Any(KeyCode.LeftControl, KeyCode.Mouse0),
            "Fire2" => Any(KeyCode.LeftAlt, KeyCode.Mouse1),
            "Fire3" => Any(KeyCode.LeftShift, KeyCode.Mouse2),
            "Jump" => Any(KeyCode.Space),
            "Submit" => Any(KeyCode.Return, KeyCode.KeypadEnter, KeyCode.Space),
            "Cancel" => Any(KeyCode.Escape),
            _ => false,
        };
    }

    private static bool Check(KeyCode code, bool held, bool pressed, bool released)
    {
        if (code is >= KeyCode.Mouse0 and <= KeyCode.Mouse6)
        {
            int button = code - KeyCode.Mouse0;
            if (Mouse is not { } mouse || !InRange(button))
                return false;
            var b = (MouseButton)button;
            return held ? mouse.IsDown(b) : pressed ? mouse.WasPressed(b) : released && mouse.WasReleased(b);
        }
        var keyboard = Keyboard;
        var key = ToKey(code);
        if (keyboard is null || key == Key.Unknown)
            return false;
        return held ? keyboard.IsDown(key) : pressed ? keyboard.WasPressed(key) : released && keyboard.WasReleased(key);
    }

    private static bool AnyKey(bool held)
    {
        var keyboard = Keyboard;
        if (keyboard is not null)
        {
            foreach (Key key in Enum.GetValues<Key>())
            {
                if (key != Key.Unknown && (held ? keyboard.IsDown(key) : keyboard.WasPressed(key)))
                    return true;
            }
        }
        for (int button = 0; button <= 2; button++)
        {
            if (held ? GetMouseButton(button) : GetMouseButtonDown(button))
                return true;
        }
        return false;
    }

    /// <summary>Клавиша Unity → клавиша движка (коды GLFW).</summary>
    internal static Key ToKey(KeyCode code)
    {
        if (code >= KeyCode.A && code <= KeyCode.Z)
            return Key.A + (code - KeyCode.A);
        if (code >= KeyCode.Alpha0 && code <= KeyCode.Alpha9)
            return Key.D0 + (code - KeyCode.Alpha0);
        if (code >= KeyCode.Keypad0 && code <= KeyCode.Keypad9)
            return Key.Keypad0 + (code - KeyCode.Keypad0);
        if (code >= KeyCode.F1 && code <= KeyCode.F12)
            return Key.F1 + (code - KeyCode.F1);
        return code switch
        {
            KeyCode.Backspace => Key.Backspace,
            KeyCode.Tab => Key.Tab,
            KeyCode.Return => Key.Enter,
            KeyCode.Pause => Key.Pause,
            KeyCode.Escape => Key.Escape,
            KeyCode.Space => Key.Space,
            KeyCode.Quote => Key.Apostrophe,
            KeyCode.Comma => Key.Comma,
            KeyCode.Minus => Key.Minus,
            KeyCode.Period => Key.Period,
            KeyCode.Slash => Key.Slash,
            KeyCode.Semicolon => Key.Semicolon,
            KeyCode.Equals => Key.Equal,
            KeyCode.LeftBracket => Key.LeftBracket,
            KeyCode.Backslash => Key.Backslash,
            KeyCode.RightBracket => Key.RightBracket,
            KeyCode.BackQuote => Key.GraveAccent,
            KeyCode.Delete => Key.Delete,
            KeyCode.KeypadPeriod => Key.KeypadDecimal,
            KeyCode.KeypadDivide => Key.KeypadDivide,
            KeyCode.KeypadMultiply => Key.KeypadMultiply,
            KeyCode.KeypadMinus => Key.KeypadSubtract,
            KeyCode.KeypadPlus => Key.KeypadAdd,
            KeyCode.KeypadEnter => Key.KeypadEnter,
            KeyCode.UpArrow => Key.Up,
            KeyCode.DownArrow => Key.Down,
            KeyCode.RightArrow => Key.Right,
            KeyCode.LeftArrow => Key.Left,
            KeyCode.Insert => Key.Insert,
            KeyCode.Home => Key.Home,
            KeyCode.End => Key.End,
            KeyCode.PageUp => Key.PageUp,
            KeyCode.PageDown => Key.PageDown,
            KeyCode.Numlock => Key.NumLock,
            KeyCode.CapsLock => Key.CapsLock,
            KeyCode.ScrollLock => Key.ScrollLock,
            KeyCode.RightShift => Key.RightShift,
            KeyCode.LeftShift => Key.LeftShift,
            KeyCode.RightControl => Key.RightControl,
            KeyCode.LeftControl => Key.LeftControl,
            KeyCode.RightAlt => Key.RightAlt,
            KeyCode.LeftAlt => Key.LeftAlt,
            KeyCode.AltGr => Key.RightAlt,
            KeyCode.LeftWindows or KeyCode.LeftCommand => Key.LeftSuper,
            KeyCode.RightWindows or KeyCode.RightCommand => Key.RightSuper,
            KeyCode.Print => Key.PrintScreen,
            KeyCode.Menu => Key.Menu,
            _ => Key.Unknown,
        };
    }

    private static KeyCode ParseKey(string name)
    {
        if (string.IsNullOrEmpty(name))
            return KeyCode.None;
        if (s_names.TryGetValue(name.Trim().ToLowerInvariant(), out var code))
            return code;
        throw new ArgumentException($"Input Key named: {name} is unknown");
    }

    private static Dictionary<string, KeyCode> BuildNames()
    {
        var names = new Dictionary<string, KeyCode>(StringComparer.Ordinal);
        for (var c = KeyCode.A; c <= KeyCode.Z; c++)
            names[((char)('a' + (c - KeyCode.A))).ToString()] = c;
        for (var c = KeyCode.Alpha0; c <= KeyCode.Alpha9; c++)
            names[((char)('0' + (c - KeyCode.Alpha0))).ToString()] = c;
        for (int i = 0; i <= 9; i++)
            names[$"[{i}]"] = KeyCode.Keypad0 + i;
        for (int i = 1; i <= 15; i++)
            names[$"f{i}"] = KeyCode.F1 + (i - 1);
        names["space"] = KeyCode.Space;
        names["enter"] = KeyCode.Return;
        names["return"] = KeyCode.Return;
        names["escape"] = KeyCode.Escape;
        names["tab"] = KeyCode.Tab;
        names["backspace"] = KeyCode.Backspace;
        names["delete"] = KeyCode.Delete;
        names["up"] = KeyCode.UpArrow;
        names["down"] = KeyCode.DownArrow;
        names["left"] = KeyCode.LeftArrow;
        names["right"] = KeyCode.RightArrow;
        names["left shift"] = KeyCode.LeftShift;
        names["right shift"] = KeyCode.RightShift;
        names["left ctrl"] = KeyCode.LeftControl;
        names["right ctrl"] = KeyCode.RightControl;
        names["left alt"] = KeyCode.LeftAlt;
        names["right alt"] = KeyCode.RightAlt;
        names["insert"] = KeyCode.Insert;
        names["home"] = KeyCode.Home;
        names["end"] = KeyCode.End;
        names["page up"] = KeyCode.PageUp;
        names["page down"] = KeyCode.PageDown;
        names["mouse 0"] = KeyCode.Mouse0;
        names["mouse 1"] = KeyCode.Mouse1;
        names["mouse 2"] = KeyCode.Mouse2;
        names["-"] = KeyCode.Minus;
        names["="] = KeyCode.Equals;
        names[","] = KeyCode.Comma;
        names["."] = KeyCode.Period;
        names["/"] = KeyCode.Slash;
        names[";"] = KeyCode.Semicolon;
        names["'"] = KeyCode.Quote;
        names["["] = KeyCode.LeftBracket;
        names["]"] = KeyCode.RightBracket;
        names["\\"] = KeyCode.Backslash;
        names["`"] = KeyCode.BackQuote;
        return names;
    }
}
