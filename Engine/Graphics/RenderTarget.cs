using Brutal.OpenGlApi;

namespace Engine.Graphics;

/// <summary>
/// Картинка в видеопамяти, в которую можно рисовать вместо экрана (кадровый буфер OpenGL).
/// Редактор рисует в такие картинки окна «Сцена» и «Игра» и показывает их в своих окнах.
/// </summary>
internal sealed class RenderTarget : IDisposable
{
    private readonly GlTexture[] _texture = new GlTexture[1];
    private readonly GlFramebuffer[] _framebuffer = new GlFramebuffer[1];
    private readonly GlTexture[] _depth = new GlTexture[1];
    private bool _created;
    private bool _disposed;
    internal static long LiveBytes;

    public int Width { get; private set; }

    public int Height { get; private set; }

    /// <summary>Номер текстуры OpenGL (для ImGui.Image).</summary>
    public uint TextureId => _texture[0].Id;

    public bool IsCreated => _created;

    /// <summary>Задать размер в пикселях. Если размер не изменился, ничего не делает.</summary>
    public unsafe void Resize(int width, int height)
    {
        width = Math.Max(1, width);
        height = Math.Max(1, height);
        if (_created && width == Width && height == Height)
            return;
        if (!_created)
        {
            OpenGl.GenTextures(_texture);
            OpenGl.GenTextures(_depth);
            OpenGl.GenFramebuffers(_framebuffer);
            _created = true;
        }
        Interlocked.Add(ref LiveBytes, 8L * ((long)width * height - (long)Width * Height));
        Width = width;
        Height = height;

        OpenGl.BindTexture(OpenGl.GL_TEXTURE_2D, _texture[0].Id);
        OpenGl.TexImage2D(OpenGl.GL_TEXTURE_2D, 0, (int)OpenGl.GL_RGBA8, width, height, 0,
            OpenGl.GL_RGBA, OpenGl.GL_UNSIGNED_BYTE, null);
        int filter = (int)OpenGl.GL_LINEAR;
        int clamp = (int)OpenGl.GL_CLAMP_TO_EDGE;
        OpenGl.TexParameterFloat(OpenGl.GL_TEXTURE_2D, OpenGl.GL_TEXTURE_MAX_LEVEL, 0);
        OpenGl.TexParameterFloat(OpenGl.GL_TEXTURE_2D, OpenGl.GL_TEXTURE_MIN_FILTER, filter);
        OpenGl.TexParameterFloat(OpenGl.GL_TEXTURE_2D, OpenGl.GL_TEXTURE_MAG_FILTER, filter);
        OpenGl.TexParameterFloat(OpenGl.GL_TEXTURE_2D, OpenGl.GL_TEXTURE_WRAP_S, clamp);
        OpenGl.TexParameterFloat(OpenGl.GL_TEXTURE_2D, OpenGl.GL_TEXTURE_WRAP_T, clamp);

        OpenGl.BindTexture(OpenGl.GL_TEXTURE_2D, _depth[0].Id);
        OpenGl.TexImage2D(OpenGl.GL_TEXTURE_2D, 0, 0x81A6, width, height, 0, 0x1902, 0x1405, null);
        OpenGl.TexParameterFloat(OpenGl.GL_TEXTURE_2D, OpenGl.GL_TEXTURE_MAX_LEVEL, 0);
        OpenGl.BindFramebuffer(OpenGl.GL_FRAMEBUFFER, _framebuffer[0]);
        OpenGl.FramebufferTexture2D(OpenGl.GL_FRAMEBUFFER, 0x8D00, OpenGl.GL_TEXTURE_2D, _depth[0].Id, 0);
        OpenGl.FramebufferTexture2D(OpenGl.GL_FRAMEBUFFER, OpenGl.GL_COLOR_ATTACHMENT0, OpenGl.GL_TEXTURE_2D, _texture[0].Id, 0);
        OpenGl.BindFramebuffer(OpenGl.GL_FRAMEBUFFER, default(GlFramebuffer));
    }

    /// <summary>Рисовать сюда: дальше всё попадает в картинку, а не на экран.</summary>
    public void Bind()
    {
        OpenGl.BindFramebuffer(OpenGl.GL_FRAMEBUFFER, _framebuffer[0]);
        OpenGl.Viewport(0, 0, Width, Height);
    }

    /// <summary>Снова рисовать на экран (в окно).</summary>
    public static void Unbind() => OpenGl.BindFramebuffer(OpenGl.GL_FRAMEBUFFER, default(GlFramebuffer));

    public void Dispose()
    {
        if (_disposed || !_created)
            return;
        _disposed = true;
        Interlocked.Add(ref LiveBytes, -8L * Width * Height);
        OpenGl.DeleteFramebuffers(_framebuffer);
        OpenGl.DeleteTextures(_texture);
        OpenGl.DeleteTextures(_depth);
    }
}
