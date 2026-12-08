using System.Runtime.InteropServices;

namespace Engine.Graphics;

/// <summary>
/// Временный обходной путь: включение прозрачности напрямую через opengl32.dll (Windows).
/// В официальных примерах BRUTAL нет вызова BlendFunc, поэтому его точное имя в биндингах
/// не подтверждено. glEnable и glBlendFunc — функции OpenGL 1.1, Windows экспортирует их
/// из opengl32.dll, и они работают с текущим контекстом, созданным через GLFW.
/// Когда найдёшь эти функции в IntelliSense (OpenGl.Enable / OpenGl.BlendFunc), замени этот класс.
/// </summary>
internal static class GlNative
{
    private const uint GlBlend = 0x0BE2;
    private const uint GlSrcAlpha = 0x0302;
    private const uint GlOneMinusSrcAlpha = 0x0303;

    [DllImport("opengl32.dll", EntryPoint = "glEnable")]
    private static extern void Enable(uint capability);

    [DllImport("opengl32.dll", EntryPoint = "glBlendFunc")]
    private static extern void BlendFunc(uint sourceFactor, uint destinationFactor);

    public static void EnableAlphaBlending()
    {
        Enable(GlBlend);
        BlendFunc(GlSrcAlpha, GlOneMinusSrcAlpha);
    }
}
