using System.Numerics;
using Engine;
using Engine.Components;
using Engine.Graphics;
using Engine.Input;
using Engine.Physics;
using Engine.Scenes;
using Engine.UI;

namespace Sandbox;

/// <summary>
/// Сцена «Физика» (Box2D): ящики и мячи падают, катятся по горкам, ездят на платформе,
/// влетают в зону-триггер. Лазер — луч (Raycast), взрыв — поиск тел в круге (OverlapCircle).
/// Панель слева — интерфейс сцены (Scene.UI): гравитация, отладочные формы, лазер.
/// </summary>
public sealed class PhysicsScene : Scene
{
    private const string DynamicTag = "Dynamic";
    private const int MaxBodies = 3000;
    private const float ExplosionRadius = 260f;

    private static readonly Color[] Palette =
    [
        Color.FromHex(0x5B8CFF), Color.FromHex(0xFF7A59), Color.FromHex(0x4CD07D),
        Color.FromHex(0xF2C94C), Color.FromHex(0xBB6BD9), Color.FromHex(0x56CCF2),
    ];

    private readonly List<Collider> _overlaps = new();
    private readonly List<GameObject> _found = new();
    private Texture _box = null!;
    private Laser _laser = null!;
    private Label _gravityLabel = null!;
    private Toggle _debugToggle = null!;
    private Toggle _laserToggle = null!;
    private float _sprayTimer;
    private float _cleanupTimer;

    protected override void OnLoad()
    {
        Game.ClearColor = new Color(0.07f, 0.08f, 0.1f);
        Camera.Position = new Vector2(ScreenWidth / 2f, ScreenHeight / 2f); // мир = экран
        _box = Content.GetOrCreate("sandbox.box", CreateBoxTexture);

        BuildLevel();
        BuildPyramid(new Vector2(640f, 680f), rows: 8, size: 36f);
        BuildUI();

        var laser = CreateGameObject("Laser");
        laser.Transform.Position = new Vector2(ScreenWidth / 2f, 30f);
        _laser = laser.AddComponent(new Laser { Visible = false });

        HudText.Title(this, "Физика", new Vector2(20f, 16f));
        HudText.Hint(this,
            "ЛКМ — ящик (Shift — струя) · ПКМ — мяч · Space — взрыв у курсора · B — 300 мячей · C — убрать всё\n" +
            "G — формы коллайдеров · L — лазер · R — заново · колесо над ползунком — точная настройка · Esc — меню · Tab — дальше");
    }

    private void BuildLevel()
    {
        var wallColor = Color.FromHex(0x3A4258);

        // Пол и стены: коллайдер без Rigidbody — неподвижный.
        CreateStatic(new Vector2(ScreenWidth / 2f, ScreenHeight - 10f), new Vector2(ScreenWidth, 20f), 0f, wallColor);
        CreateStatic(new Vector2(10f, ScreenHeight / 2f), new Vector2(20f, ScreenHeight * 2f), 0f, wallColor);
        CreateStatic(new Vector2(ScreenWidth - 10f, ScreenHeight / 2f), new Vector2(20f, ScreenHeight * 2f), 0f, wallColor);

        // Горки.
        CreateStatic(new Vector2(330f, 420f), new Vector2(340f, 16f), 0.32f, wallColor);
        CreateStatic(new Vector2(960f, 300f), new Vector2(340f, 16f), -0.32f, wallColor);

        // Отрезок (EdgeCollider): тонкая наклонная полка.
        var shelf = CreateGameObject("Shelf");
        shelf.Transform.Position = new Vector2(1060f, 470f);
        shelf.AddComponent(new EdgeCollider { PointA = new Vector2(-110f, -20f), PointB = new Vector2(110f, 20f), Friction = 0.2f });

        // Платформа: кинематическое тело, ездит туда-сюда и везёт ящики.
        var platform = CreateGameObject("Platform");
        platform.Transform.Position = new Vector2(420f, 560f);
        platform.Transform.Scale = new Vector2(200f, 16f) / _box.Width;
        platform.AddComponent(new SpriteRenderer { Texture = _box, Color = Color.FromHex(0xF2994A) });
        platform.AddComponent(new Rigidbody { Type = BodyType.Kinematic });
        platform.AddComponent(new BoxCollider());
        platform.AddComponent(new MovingPlatform { From = new Vector2(330f, 560f), To = new Vector2(540f, 560f), Period = 5f });

        // Зона-триггер справа внизу: тела проходят сквозь неё, а она их считает.
        var zone = CreateGameObject("TriggerZone");
        zone.Transform.Position = new Vector2(1130f, 600f);
        zone.AddComponent(new BoxCollider { Size = new Vector2(220f, 180f), IsTrigger = true });
        zone.AddComponent(new TriggerZone { Size = new Vector2(220f, 180f) });
    }

    private void BuildPyramid(Vector2 bottomCenter, int rows, float size)
    {
        for (int row = 0; row < rows; row++)
        {
            int count = rows - row;
            float y = bottomCenter.Y - size / 2f - row * size;
            float startX = bottomCenter.X - (count - 1) * size / 2f;
            for (int i = 0; i < count; i++)
                CreateBox(new Vector2(startX + i * size, y), new Vector2(size), Palette[(row + i) % Palette.Length]);
        }
    }

    private void BuildUI()
    {
        // Интерфейс сцены: панель с настройками физики. Клики по ней не создают ящики (Mouse.IsOverUI).
        var panel = UI.Add(new StackPanel
        {
            Position = new Vector2(20f, 80f),
            Size = new Vector2(280f, 0f),
            ShowBackground = true,
            Background = Color.FromHex(0x1B1F2A, 0.85f),
            Padding = 14f,
            Spacing = 8f,
        });

        _gravityLabel = panel.Add(new Label());
        var gravity = panel.Add(new Slider { Min = -400f, Max = 2000f, Step = 10f });
        gravity.ValueChanged += value =>
        {
            Physics.Gravity = new Vector2(0f, value);
            _gravityLabel.Text = $"Гравитация: {value:0} px/с²";
            // Спящие тела не заметят новую гравитацию — будим всех.
            _found.Clear();
            FindAllWithTag(DynamicTag, _found);
            foreach (var body in _found)
                body.GetComponent<Rigidbody>()?.WakeUp();
            _found.Clear();
        };
        gravity.Value = Physics.Gravity.Y;

        _debugToggle = panel.Add(new Toggle("Формы коллайдеров (G)", false, on => Physics.DebugDraw = on));
        _laserToggle = panel.Add(new Toggle("Лазер (L)", false, on => _laser.Visible = on));
        panel.Add(new Button("Взрыв в центре", () => Explode(new Vector2(ScreenWidth / 2f, ScreenHeight - 60f))));
        panel.Add(new Button("Заново (R)", () => Game.LoadScene(new PhysicsScene())));
    }

    protected override void OnUpdate(float dt)
    {
        if (Keyboard.WasPressed(Key.G))
            _debugToggle.IsOn = !_debugToggle.IsOn;
        if (Keyboard.WasPressed(Key.L))
            _laserToggle.IsOn = !_laserToggle.IsOn;
        if (Keyboard.WasPressed(Key.R))
            Game.LoadScene(new PhysicsScene());
        if (Keyboard.WasPressed(Key.C))
            ClearBodies();
        if (Keyboard.WasPressed(Key.B))
            SpawnRain(300);

        // Раз в секунду убираем тела, улетевшие далеко за экран (например, при отрицательной гравитации).
        _cleanupTimer -= dt;
        if (_cleanupTimer <= 0f)
        {
            _cleanupTimer = 1f;
            RemoveLostBodies();
        }

        if (!Mouse.IsInsideScreen || Mouse.IsOverUI)
            return;

        Vector2 world = Mouse.GetWorldPosition(Camera);
        bool spray = Keyboard.IsDown(Key.LeftShift) || Keyboard.IsDown(Key.RightShift);

        if (Mouse.WasPressed(MouseButton.Left) && !spray)
            CreateBox(world, RandomBoxSize(), RandomColor());

        if (spray && Mouse.IsDown(MouseButton.Left))
        {
            _sprayTimer -= dt;
            if (_sprayTimer <= 0f)
            {
                _sprayTimer = 0.03f;
                CreateBox(world + RandomOffset(10f), RandomBoxSize() * 0.7f, RandomColor());
            }
        }

        if (Mouse.WasPressed(MouseButton.Right))
            CreateBall(world, 10f + Random.Shared.NextSingle() * 14f, RandomColor());

        if (Keyboard.WasPressed(Key.Space))
            Explode(world);
    }

    // ---------- Создание объектов ----------

    private GameObject CreateStatic(Vector2 position, Vector2 size, float rotation, Color color)
    {
        var wall = CreateGameObject("Wall");
        wall.Transform.Position = position;
        wall.Transform.Rotation = rotation;
        wall.Transform.Scale = size / _box.Width; // картинка 32×32 растягивается до нужного размера
        wall.AddComponent(new SpriteRenderer { Texture = _box, Color = color });
        wall.AddComponent(new BoxCollider()); // размер — по спрайту с учётом масштаба
        return wall;
    }

    private void CreateBox(Vector2 position, Vector2 size, Color color)
    {
        if (!CanSpawn())
            return;
        var box = CreateGameObject("Box");
        box.Tag = DynamicTag;
        box.Transform.Position = position;
        box.Transform.Rotation = Random.Shared.NextSingle() * 0.4f - 0.2f;
        box.Transform.Scale = size / _box.Width;
        box.AddComponent(new SpriteRenderer { Texture = _box, Color = color });
        box.AddComponent(new Rigidbody());
        box.AddComponent(new BoxCollider { Friction = 0.6f, Bounciness = 0.05f });
        box.AddComponent(new ImpactSound { Pitch = Math.Clamp(40f / MathF.Max(size.X, size.Y), 0.7f, 1.6f) });
    }

    private void CreateBall(Vector2 position, float radius, Color color)
    {
        if (!CanSpawn())
            return;
        var ball = CreateGameObject("Ball");
        ball.Tag = DynamicTag;
        ball.Transform.Position = position;
        ball.Transform.Scale = new Vector2(radius * 2f / SandboxAssets.Circle.Width);
        ball.AddComponent(new SpriteRenderer { Texture = SandboxAssets.Circle, Color = color });
        ball.AddComponent(new Rigidbody { LinearDamping = 0.05f });
        ball.AddComponent(new CircleCollider { Bounciness = 0.55f, Friction = 0.3f, Density = 0.8f });
        ball.AddComponent(new ImpactSound { Pitch = Math.Clamp(16f / radius, 0.8f, 2f) });
    }

    private void SpawnRain(int count)
    {
        for (int i = 0; i < count; i++)
        {
            var position = new Vector2(80f + Random.Shared.NextSingle() * (ScreenWidth - 160f), -40f - Random.Shared.NextSingle() * 600f);
            CreateBall(position, 6f + Random.Shared.NextSingle() * 8f, RandomColor());
        }
    }

    private void RemoveLostBodies()
    {
        _found.Clear();
        FindAllWithTag(DynamicTag, _found);
        foreach (var body in _found)
        {
            var position = body.Transform.Position;
            if (position.Y < -1500f || position.Y > ScreenHeight + 500f || position.X < -500f || position.X > ScreenWidth + 500f)
                body.Destroy();
        }
        _found.Clear();
    }

    private void ClearBodies()
    {
        _found.Clear();
        FindAllWithTag(DynamicTag, _found);
        foreach (var body in _found)
            body.Destroy();
        _found.Clear();
    }

    /// <summary>Взрыв: все тела в радиусе получают толчок от центра — тем сильнее, чем ближе.</summary>
    private void Explode(Vector2 center)
    {
        Physics.OverlapCircle(center, ExplosionRadius, _overlaps);
        foreach (var collider in _overlaps)
        {
            if (collider.Rigidbody is not { Type: BodyType.Dynamic } body)
                continue;
            Vector2 away = body.Position - center;
            float distance = MathF.Max(away.Length(), 1f);
            float strength = 1f - MathF.Min(distance / ExplosionRadius, 1f);
            // Импульс = масса × изменение скорости: лёгкие и тяжёлые разлетаются одинаково быстро.
            Vector2 push = away / distance * (300f + 1300f * strength) + new Vector2(0f, -250f * strength);
            body.AddImpulse(push * body.Mass);
            body.AddAngularImpulse((Random.Shared.NextSingle() - 0.5f) * 400f * body.Mass);
        }
        float pan = center.X / ScreenWidth * 2f - 1f;
        Game.Audio.Play(SandboxAssets.Boom, 0.9f, 0.9f + Random.Shared.NextSingle() * 0.2f, pan * 0.6f);
    }

    private bool CanSpawn() => Physics.BodyCount < MaxBodies;

    private static Vector2 RandomBoxSize() =>
        new(24f + Random.Shared.NextSingle() * 30f, 24f + Random.Shared.NextSingle() * 30f);

    private static Color RandomColor() => Palette[Random.Shared.Next(Palette.Length)];

    private static Vector2 RandomOffset(float range) =>
        new((Random.Shared.NextSingle() - 0.5f) * range, (Random.Shared.NextSingle() - 0.5f) * range);

    /// <summary>Картинка ящика 32×32: светлая середина и тёмная рамка (тонируется цветом).</summary>
    private static Texture CreateBoxTexture()
    {
        const int size = 32;
        var pixels = new byte[size * size * 4];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                int edge = Math.Min(Math.Min(x, y), Math.Min(size - 1 - x, size - 1 - y));
                byte value = edge < 2 ? (byte)150 : (byte)(235 - y); // рамка и лёгкий градиент
                int i = (y * size + x) * 4;
                pixels[i] = pixels[i + 1] = pixels[i + 2] = value;
                pixels[i + 3] = 255;
            }
        }
        return Texture.FromPixels(pixels, size, size, pixelArt: true);
    }
}
