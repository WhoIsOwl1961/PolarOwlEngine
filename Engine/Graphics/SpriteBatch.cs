using System.Numerics;
using Brutal.OpenGlApi;

namespace Engine.Graphics;

/// <summary>
/// Пакетный рендер 2D-спрайтов: копит спрайты и рисует их одним вызовом на каждую смену текстуры.
/// Использование: Begin(камера) → Draw(...) много раз → End().
/// Begin() без камеры — экранные координаты (для интерфейса).
/// </summary>
public sealed class SpriteBatch : IDisposable
{
    /// <summary>Сколько спрайтов помещается в один вызов отрисовки.</summary>
    public const int MaxSprites = 4096;

    private const int FloatsPerVertex = 8;     // x, y, u, v, r, g, b, a
    private const int VerticesPerSprite = 6;   // два треугольника
    private const int FloatsPerSprite = FloatsPerVertex * VerticesPerSprite;
    private const int SmallestBucket = 64;     // спрайтов

    private readonly float[] _vertices = new float[MaxSprites * FloatsPerSprite];

    // Буферы на 64, 128, ... 4096 спрайтов: отправляем в видеокарту массив подходящего
    // размера, а не всегда максимальный, и при этом ничего не выделяем каждый кадр.
    private readonly float[][] _uploadBuckets;

    // Объекты OpenGL из BRUTAL живут внутри замыканий: так код не зависит от точных
    // имён их типов. Когда освоишься с API, можно заменить замыкания на обычные поля.
    private readonly Action _bindPipeline;
    private readonly Action<float[]> _upload;
    private readonly Action<int> _draw;
    private readonly Action _destroy;

    private Texture? _texture;
    private int _spriteCount;
    private Matrix3x2 _worldToClip = Matrix3x2.Identity;
    private bool _active;
    private bool _disposed;

    internal SpriteBatch(int screenWidth, int screenHeight)
    {
        ScreenWidth = screenWidth;
        ScreenHeight = screenHeight;

        var buckets = new List<float[]>();
        for (int sprites = SmallestBucket; sprites <= MaxSprites; sprites *= 2)
            buckets.Add(new float[sprites * FloatsPerSprite]);
        _uploadBuckets = buckets.ToArray();

        var vertexShader = OpenGl.CreateShader(GlShaderType.Vertex).SetSource(Shaders.SpriteVertex).Compile();
        var fragmentShader = OpenGl.CreateShader(GlShaderType.Fragment).SetSource(Shaders.SpriteFragment).Compile();
        var program = OpenGl.CreateProgram().Attach(vertexShader, fragmentShader).Link();

        var vao = OpenGl.GenVertexArray();
        vao.Bind();
        var vbo = OpenGl.GenBuffer();
        vbo.Bind(GlBindTarget.ArrayBuffer);
        OpenGl.BufferData(GlBindTarget.ArrayBuffer, _uploadBuckets[0], GlBufferUsage.DynamicDraw);

        // Формат вершины: позиция (2), UV (2), цвет (4).
        const int stride = FloatsPerVertex * sizeof(float);
        OpenGl.VertexAttribute(new GlAttribute(0, 2, OpenGl.GL_FLOAT, GlScaling.Float, stride, 0));
        OpenGl.EnableVertexAttribArray(0);
        OpenGl.VertexAttribute(new GlAttribute(1, 2, OpenGl.GL_FLOAT, GlScaling.Float, stride, 2 * sizeof(float)));
        OpenGl.EnableVertexAttribArray(1);
        OpenGl.VertexAttribute(new GlAttribute(2, 4, OpenGl.GL_FLOAT, GlScaling.Float, stride, 4 * sizeof(float)));
        OpenGl.EnableVertexAttribArray(2);

        _bindPipeline = () =>
        {
            program.Use();
            vao.Bind();
            vbo.Bind(GlBindTarget.ArrayBuffer);
        };
        _upload = data => OpenGl.BufferData(GlBindTarget.ArrayBuffer, data, GlBufferUsage.DynamicDraw);
        _draw = vertexCount => OpenGl.Draw(GlTopology.Triangles, vertexCount, 1, 0, 0);
        _destroy = () =>
        {
            OpenGl.DeleteVertexArrays([vao]);
            OpenGl.DeleteBuffers([vbo]);
            program.Dispose();
            fragmentShader.Dispose();
            vertexShader.Dispose();
        };

        Pixel = Texture.CreateSolid(Color.White);
    }

    /// <summary>Белый пиксель 1×1: из него рисуются прямоугольники.</summary>
    public Texture Pixel { get; }

    public int ScreenWidth { get; }

    public int ScreenHeight { get; }

    /// <summary>Вызовов отрисовки за прошлый кадр. Чем меньше, тем лучше.</summary>
    public int DrawCalls { get; private set; }

    /// <summary>Спрайтов за прошлый кадр.</summary>
    public int SpritesDrawn { get; private set; }

    public void Begin(Camera2D? camera = null)
    {
        if (_active)
            throw new InvalidOperationException("SpriteBatch.Begin вызван второй раз без End.");
        _active = true;

        Matrix3x2 view = camera?.GetViewMatrix(ScreenWidth, ScreenHeight) ?? Matrix3x2.Identity;
        // Экранные пиксели (0..W, 0..H, Y вниз) → clip space OpenGL (-1..1, Y вверх).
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

        // Поворот вокруг origin → перенос в позицию → камера → clip space.
        Matrix3x2 transform =
            Matrix3x2.CreateRotation(rotation) *
            Matrix3x2.CreateTranslation(position) *
            _worldToClip;

        float left = -origin.X * scale.X;
        float top = -origin.Y * scale.Y;
        float right = left + src.Width * scale.X;
        float bottom = top + src.Height * scale.Y;

        Vector2 topLeft = Vector2.Transform(new Vector2(left, top), transform);
        Vector2 topRight = Vector2.Transform(new Vector2(right, top), transform);
        Vector2 bottomRight = Vector2.Transform(new Vector2(right, bottom), transform);
        Vector2 bottomLeft = Vector2.Transform(new Vector2(left, bottom), transform);

        float invWidth = 1f / texture.Width;
        float invHeight = 1f / texture.Height;
        float u0 = src.X * invWidth;
        float v0 = src.Y * invHeight;
        float u1 = src.Right * invWidth;
        float v1 = src.Bottom * invHeight;

        int i = _spriteCount * FloatsPerSprite;
        PutVertex(ref i, topLeft, u0, v0, color);
        PutVertex(ref i, topRight, u1, v0, color);
        PutVertex(ref i, bottomRight, u1, v1, color);
        PutVertex(ref i, topLeft, u0, v0, color);
        PutVertex(ref i, bottomRight, u1, v1, color);
        PutVertex(ref i, bottomLeft, u0, v1, color);

        _spriteCount++;
        SpritesDrawn++;
    }

    /// <summary>Залитый прямоугольник (например, полоска здоровья).</summary>
    public void DrawRect(Vector2 position, Vector2 size, Color color) =>
        Draw(Pixel, position, null, color, 0f, Vector2.Zero, size);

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
        _destroy();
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

        int floatCount = _spriteCount * FloatsPerSprite;
        float[] bucket = PickBucket(floatCount);
        Array.Copy(_vertices, bucket, floatCount);

        _bindPipeline();
        _texture.Bind();
        _upload(bucket);
        _draw(_spriteCount * VerticesPerSprite);

        DrawCalls++;
        _spriteCount = 0;
    }

    private float[] PickBucket(int floatCount)
    {
        foreach (float[] bucket in _uploadBuckets)
        {
            if (bucket.Length >= floatCount)
                return bucket;
        }
        return _uploadBuckets[^1];
    }

    private void PutVertex(ref int index, Vector2 position, float u, float v, Color color)
    {
        float[] data = _vertices;
        data[index] = position.X;
        data[index + 1] = position.Y;
        data[index + 2] = u;
        data[index + 3] = v;
        data[index + 4] = color.R;
        data[index + 5] = color.G;
        data[index + 6] = color.B;
        data[index + 7] = color.A;
        index += FloatsPerVertex;
    }
}
