using System.Numerics;
using System.Runtime.InteropServices;
using Brutal.OpenGlApi;

namespace Engine.Graphics;

/// <summary>
/// Пакетный рендер 2D-спрайтов: копит спрайты и рисует их одним вызовом на каждую смену текстуры.
/// Использование: Begin(камера) → Draw(...) много раз → End().
/// Begin() без камеры — экранные координаты игры (для интерфейса).
/// </summary>
public sealed class SpriteBatch : IDisposable
{
    /// <summary>Сколько спрайтов помещается в один вызов отрисовки.</summary>
    public const int MaxSprites = 8192;

    private readonly SpriteInstance[] _instances = new SpriteInstance[MaxSprites];

    private readonly GlShader _vertexShader;
    private readonly GlShader _fragmentShader;
    private readonly GlProgram _program;
    private readonly GlVertexArray _vertexArray;
    private readonly GlBuffer _vertexBuffer;
    private readonly GlBuffer _indexBuffer;

    private Texture? _texture;
    private int _spriteCount;
    private Matrix3x2 _worldToClip = Matrix3x2.Identity;
    private bool _active;
    private bool _disposed;

    internal unsafe SpriteBatch(int screenWidth, int screenHeight)
    {
        ScreenWidth = screenWidth;
        ScreenHeight = screenHeight;

        _vertexShader = OpenGl.CreateShader(GlShaderType.Vertex).SetSource(Shaders.SpriteVertex).Compile();
        _fragmentShader = OpenGl.CreateShader(GlShaderType.Fragment).SetSource(Shaders.SpriteFragment).Compile();
        _program = OpenGl.CreateProgram().Attach(_vertexShader, _fragmentShader).Link();

        _vertexArray = OpenGl.GenVertexArray();
        _vertexArray.Bind();

        _vertexBuffer = OpenGl.GenBuffer();
        _vertexBuffer.Bind(GlBindTarget.ArrayBuffer);
        // Origin, two edges, UV rectangle and RGBA8. One record per quad.
        for (uint i = 0; i < 5; i++)
        {
            OpenGl.VertexAttribute(i == 4
                ? new GlAttribute(i, 4, OpenGl.GL_UNSIGNED_BYTE, GlScaling.Normalized, 44, 40)
                : new GlAttribute(i, i == 3 ? 4 : 2, OpenGl.GL_FLOAT, GlScaling.Float, 44, (int)i*8));
            OpenGl.EnableVertexAttribArray(i);
            OpenGl.Native.glVertexAttribDivisor(i, 1);
        }
        ushort[] indices = [0,1,2,0,2,3];
        _indexBuffer = OpenGl.GenBuffer();
        _indexBuffer.Bind(GlBindTarget.ElementArrayBuffer);
        OpenGl.BufferData<ushort>(GlBindTarget.ElementArrayBuffer, new ReadOnlySpan<ushort>(indices), GlBufferUsage.StaticDraw);

        Pixel = Texture.CreateSolid(Color.White);
    }

    /// <summary>Белый пиксель 1×1: из него рисуются прямоугольники.</summary>
    public Texture Pixel { get; }

    /// <summary>Ширина экрана игры в виртуальных пикселях.</summary>
    public int ScreenWidth { get; private set; }

    /// <summary>Высота экрана игры в виртуальных пикселях.</summary>
    public int ScreenHeight { get; private set; }

    /// <summary>Редактор: рисовать в область другого размера (окно «Сцена»). Потом верни размер игры.</summary>
    internal void SetScreenSize(int width, int height)
    {
        if (_active)
            throw new InvalidOperationException("Размер меняется только между Begin и End.");
        ScreenWidth = Math.Max(1, width);
        ScreenHeight = Math.Max(1, height);
    }

    /// <summary>Вызовов отрисовки за прошлый кадр. Чем меньше, тем лучше.</summary>
    public int DrawCalls { get; private set; }

    /// <summary>Спрайтов за прошлый кадр.</summary>
    public int SpritesDrawn { get; private set; }

    /// <summary>
    /// Видимая область в координатах текущего Begin (мир с камерой или экран без неё).
    /// По ней рисующие компоненты пропускают то, что за краем экрана.
    /// </summary>
    public RectF ViewBounds { get; private set; }

    /// <summary>Виден ли круг с таким центром и радиусом (грубая, но быстрая проверка).</summary>
    public bool IsVisible(Vector2 center, float radius) => ViewBounds.IntersectsCircle(center, radius);

    public void Begin(Camera2D? camera = null)
    {
        if (_active)
            throw new InvalidOperationException("SpriteBatch.Begin вызван второй раз без End.");
        _active = true;

        ViewBounds = camera is null ? new RectF(0f, 0f, ScreenWidth, ScreenHeight) : GetWorldBounds(camera);

        Matrix3x2 view = camera?.GetViewMatrix(ScreenWidth, ScreenHeight) ?? Matrix3x2.Identity;
        // Экранные пиксели игры (0..W, 0..H, Y вниз) → clip space OpenGL (-1..1, Y вверх).
        Matrix3x2 screenToClip =
            Matrix3x2.CreateScale(2f / ScreenWidth, -2f / ScreenHeight) *
            Matrix3x2.CreateTranslation(-1f, 1f);
        _worldToClip = view * screenToClip;
    }

    /// <summary>
    /// Редактор: Begin со своей матрицей «мир → пиксели области рисования» (камера окна «Сцена»).
    /// </summary>
    internal void Begin(Matrix3x2 view)
    {
        if (_active)
            throw new InvalidOperationException("SpriteBatch.Begin вызван второй раз без End.");
        _active = true;

        // Видимая область: углы области рисования, переведённые обратно в мир.
        if (Matrix3x2.Invert(view, out var inverse))
        {
            Vector2 a = Vector2.Transform(Vector2.Zero, inverse);
            Vector2 b = Vector2.Transform(new Vector2(ScreenWidth, 0f), inverse);
            Vector2 c = Vector2.Transform(new Vector2(0f, ScreenHeight), inverse);
            Vector2 d = Vector2.Transform(new Vector2(ScreenWidth, ScreenHeight), inverse);
            ViewBounds = RectF.FromMinMax(Vector2.Min(Vector2.Min(a, b), Vector2.Min(c, d)), Vector2.Max(Vector2.Max(a, b), Vector2.Max(c, d)));
        }
        else
        {
            ViewBounds = new RectF(0f, 0f, ScreenWidth, ScreenHeight);
        }

        Matrix3x2 screenToClip =
            Matrix3x2.CreateScale(2f / ScreenWidth, -2f / ScreenHeight) *
            Matrix3x2.CreateTranslation(-1f, 1f);
        _worldToClip = view * screenToClip;
    }

    /// <summary>Нарисовать текстуру целиком, левый верхний угол в position.</summary>
    public void Draw(Texture texture, Vector2 position, Color color) =>
        Draw(texture, position, null, color, 0f, Vector2.Zero, Vector2.One);

    /// <summary>Нарисовать с поворотом и равномерным масштабом. origin — точка вращения в пикселях текстуры.</summary>
    public void Draw(Texture texture, Vector2 position, Color color, float rotation, Vector2 origin, float scale) =>
        Draw(texture, position, null, color, rotation, origin, new Vector2(scale));

    /// <summary>
    /// Полная версия. source — кусок текстуры (кадр из атласа), null = вся текстура.
    /// rotation в радианах, origin в пикселях исходного кадра, отрицательный scale.X отражает спрайт.
    /// </summary>
    public void Draw(Texture texture, Vector2 position, RectInt? source, Color color,
        float rotation, Vector2 origin, Vector2 scale)
    {
        if (!_active)
            throw new InvalidOperationException("Сначала вызови SpriteBatch.Begin.");

        if (!ReferenceEquals(texture, _texture))
        {
            Flush();
            _texture = texture;
        }
        else if (_spriteCount == MaxSprites)
        {
            Flush();
        }

        RectInt src = source ?? new RectInt(0, 0, texture.Width, texture.Height);

        float left = -origin.X * scale.X;
        float top = -origin.Y * scale.Y;
        float width = src.Width * scale.X;
        float height = src.Height * scale.Y;

        float cos = 1f;
        float sin = 0f;
        if (rotation != 0f)
            (sin, cos) = MathF.SinCos(rotation);

        // Левый верхний угол и две стороны спрайта в мире (с учётом поворота вокруг origin).
        var corner = position + new Vector2(left * cos - top * sin, left * sin + top * cos);
        var side = new Vector2(width * cos, width * sin);
        var down = new Vector2(-height * sin, height * cos);

        // В clip space переводим одну точку и два вектора, а не четыре точки.
        Vector2 p0 = Vector2.Transform(corner, _worldToClip);
        Vector2 ax = Vector2.TransformNormal(side, _worldToClip);
        Vector2 ay = Vector2.TransformNormal(down, _worldToClip);

        float invWidth = 1f / texture.Width;
        float invHeight = 1f / texture.Height;
        float u0 = src.X * invWidth;
        float v0 = src.Y * invHeight;
        float u1 = src.Right * invWidth;
        float v1 = src.Bottom * invHeight;
        uint packed = PackColor(color);

        _instances[_spriteCount++] = new(p0, ax, ay, new(u0,v0,u1,v1), packed);
        SpritesDrawn++;
    }

    /// <summary>Залитый прямоугольник (например, полоска здоровья).</summary>
    public void DrawRect(Vector2 position, Vector2 size, Color color) =>
        Draw(Pixel, position, null, color, 0f, Vector2.Zero, size);

    /// <summary>Залитый прямоугольник.</summary>
    public void DrawRect(RectF rect, Color color) =>
        Draw(Pixel, new Vector2(rect.X, rect.Y), null, color, 0f, Vector2.Zero, new Vector2(rect.Width, rect.Height));

    /// <summary>
    /// «Девять кусков»: углы текстуры рисуются без растяжения, края тянутся в одну сторону,
    /// середина — в обе. Так рамки и скруглённые панели любого размера не искажаются.
    /// border — ширина угла в пикселях текстуры, cornerSize — его размер на экране (по умолчанию = border).
    /// </summary>
    public void DrawNineSlice(Texture texture, RectF rect, int border, Color color, float cornerSize = -1f)
    {
        if (rect.Width <= 0f || rect.Height <= 0f)
            return;

        float corner = cornerSize < 0f ? border : cornerSize;
        // Маленький прямоугольник: углы не могут быть больше половины стороны.
        float cornerX = MathF.Min(corner, rect.Width / 2f);
        float cornerY = MathF.Min(corner, rect.Height / 2f);
        int middleWidth = texture.Width - border * 2;
        int middleHeight = texture.Height - border * 2;

        // Три колонки и три строки: (позиция на экране, ширина на экране, кусок текстуры).
        float x0 = rect.X, x1 = rect.X + cornerX, x2 = rect.Right - cornerX;
        float y0 = rect.Y, y1 = rect.Y + cornerY, y2 = rect.Bottom - cornerY;
        float midW = x2 - x1, midH = y2 - y1;

        for (int row = 0; row < 3; row++)
        {
            float y = row == 0 ? y0 : row == 1 ? y1 : y2;
            float h = row == 1 ? midH : cornerY;
            int srcY = row == 0 ? 0 : row == 1 ? border : border + middleHeight;
            int srcH = row == 1 ? middleHeight : border;
            if (h <= 0f || srcH <= 0)
                continue;

            for (int column = 0; column < 3; column++)
            {
                float x = column == 0 ? x0 : column == 1 ? x1 : x2;
                float w = column == 1 ? midW : cornerX;
                int srcX = column == 0 ? 0 : column == 1 ? border : border + middleWidth;
                int srcW = column == 1 ? middleWidth : border;
                if (w <= 0f || srcW <= 0)
                    continue;

                Draw(texture, new Vector2(x, y), new RectInt(srcX, srcY, srcW, srcH), color, 0f, Vector2.Zero,
                    new Vector2(w / srcW, h / srcH));
            }
        }
    }

    /// <summary>
    /// Текст. position — левый верхний угол блока; \n переносит строку.
    /// align выравнивает строки внутри блока (по самой длинной строке).
    /// </summary>
    public void DrawString(Font font, string text, Vector2 position, Color color, float scale = 1f,
        TextAlign align = TextAlign.Left)
    {
        if (string.IsNullOrEmpty(text))
            return;

        float blockWidth = align == TextAlign.Left ? 0f : font.MeasureString(text, scale).X;
        float lineHeight = font.LineHeight * scale;
        var glyphScale = new Vector2(scale);
        float y = position.Y;
        int lineStart = 0;

        while (lineStart <= text.Length)
        {
            float x = position.X + AlignOffset(font, text, lineStart, scale, blockWidth, align);
            int i = lineStart;
            for (; i < text.Length && text[i] != '\n'; i++)
            {
                if (text[i] == '\r')
                    continue;
                var glyph = font.GetGlyph(text[i]);
                if (glyph.Source.Width > 0)
                {
                    var glyphPosition = new Vector2(x + glyph.OffsetX * scale, y + glyph.OffsetY * scale);
                    Draw(font.Texture, glyphPosition, glyph.Source, color, 0f, Vector2.Zero, glyphScale);
                }
                x += glyph.Advance * scale;
            }
            lineStart = i + 1;
            y += lineHeight;
        }
    }

    private static float AlignOffset(Font font, string text, int lineStart, float scale, float blockWidth, TextAlign align)
    {
        if (align == TextAlign.Left)
            return 0f;
        float free = blockWidth - font.MeasureLine(text, lineStart, scale);
        return align == TextAlign.Center ? free / 2f : free;
    }

    private RectF GetWorldBounds(Camera2D camera)
    {
        // Углы экрана в мире; при повёрнутой камере берём охватывающий прямоугольник.
        Vector2 a = camera.ScreenToWorld(Vector2.Zero, ScreenWidth, ScreenHeight);
        Vector2 b = camera.ScreenToWorld(new Vector2(ScreenWidth, 0f), ScreenWidth, ScreenHeight);
        Vector2 c = camera.ScreenToWorld(new Vector2(0f, ScreenHeight), ScreenWidth, ScreenHeight);
        Vector2 d = camera.ScreenToWorld(new Vector2(ScreenWidth, ScreenHeight), ScreenWidth, ScreenHeight);
        return RectF.FromMinMax(Vector2.Min(Vector2.Min(a, b), Vector2.Min(c, d)), Vector2.Max(Vector2.Max(a, b), Vector2.Max(c, d)));
    }

    public void DrawParticles(GpuParticles particles, Texture texture, int tick)
    {
        if (!_active) throw new InvalidOperationException("Сначала вызови SpriteBatch.Begin.");
        Flush();
        using var profile = CpuProfiler.Scope("Render.2D.GpuParticlesSubmit");
        particles.Draw(texture, _worldToClip, tick);
        DrawCalls++;
        SpritesDrawn += particles.Count;
    }

    public void End()
    {
        if (!_active)
            throw new InvalidOperationException("SpriteBatch.End вызван без Begin.");
        Flush();
        _active = false;
        _texture = null;
    }

    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        Pixel.Dispose();
        OpenGl.DeleteVertexArrays([_vertexArray]);
        OpenGl.DeleteBuffers([_vertexBuffer, _indexBuffer]);
        _program.Dispose();
        _fragmentShader.Dispose();
        _vertexShader.Dispose();
    }

    internal void ResetStats()
    {
        DrawCalls = 0;
        SpritesDrawn = 0;
    }

    private void Flush()
    {
        if (_spriteCount == 0 || _texture is null)
            return;
        using var profile = CpuProfiler.Scope("Render.2D.SpriteBatchFlush");

        _program.Use();
        _vertexArray.Bind();
        _vertexBuffer.Bind(GlBindTarget.ArrayBuffer);
        _texture.Bind();

        OpenGl.BufferData<SpriteInstance>(GlBindTarget.ArrayBuffer,
            _instances.AsSpan(0, _spriteCount), GlBufferUsage.DynamicDraw);
        OpenGl.DrawIndexed(GlTopology.Triangles, GlIndexType.UShort, 6, _spriteCount, 0, 0, 0);

        DrawCalls++;
        _spriteCount = 0;
    }

    private static uint PackColor(Color color) =>
        ToByte(color.R) | (ToByte(color.G) << 8) | (ToByte(color.B) << 16) | (ToByte(color.A) << 24);

    private static uint ToByte(float value) => (uint)(Math.Clamp(value, 0f, 1f) * 255f + 0.5f);

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct SpriteInstance(Vector2 Origin, Vector2 X, Vector2 Y, Vector4 UV, uint Color);
}
