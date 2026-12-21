namespace Engine;

/// <summary>
/// Строки для экрана титров: BRUTAL и библиотеки, которые идут вместе с игрой.
/// Копирайт BRUTAL в титрах обязателен (лицензия BRUTAL, пункт 2.1) — добавь эти строки в свои титры.
/// Полные тексты лицензий лежат рядом с игрой: NOTICE.txt и папка LICENSES.
/// </summary>
public static class EngineCredits
{
    public static IReadOnlyList<string> Lines { get; } =
    [
        "Сделано на BRUTAL — www.ahwoo.com/brutal",
        "BRUTAL game development framework is Copyright (c) 2024 Ahwoo Limited.",
        "Box2D — Copyright (c) 2022 Erin Catto (MIT)",
        "OpenAL Soft — LGPL-2.0-or-later, openal-soft.org",
        "GLFW — Copyright (c) 2002-2006 Marcus Geelnard, (c) 2006-2019 Camilla Löwy (zlib)",
        "glad — Copyright (c) 2013-2021 David Herberth (MIT); OpenGL и Vulkan — The Khronos Group Inc. (Apache-2.0)",
        "stb — Sean Barrett (MIT / Unlicense)",
        "Dear ImGui — Copyright (c) 2014-2025 Omar Cornut (MIT)",
        "Шрифт DejaVu — свободная лицензия Bitstream Vera / DejaVu",
    ];

    /// <summary>Все строки одним текстом (через перевод строки).</summary>
    public static string Text => string.Join("\n", Lines);
}
