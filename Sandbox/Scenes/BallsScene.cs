using System.Numerics;
using Engine.Components;
using Engine.Graphics;
using Engine.Input;
using Engine.Scenes;

namespace Sandbox;

/// <summary>
/// Сцена «Мячики»: создание и удаление объектов на лету. Мячики прыгают по экрану
/// и сами удаляются через несколько секунд (компонент Lifetime).
/// </summary>
public sealed class BallsScene : Scene
{
    private const string BallTag = "Ball";
    private const float SpawnInterval = 0.02f;

    private readonly List<GameObject> _found = new();
    private float _spawnTimer;
    private int _hudObjects;
    private int _shownCount = -1;
    private TextRenderer _counter = null!;

    protected override void OnLoad()
    {
        Game.ClearColor = new Color(0.1f, 0.09f, 0.14f);

        // Камера смотрит в центр экрана: координаты мира совпадают с экранными.
        Camera.Position = new Vector2(ScreenWidth / 2f, ScreenHeight / 2f);

        var hud = CreateGameObject("HUD");
        hud.AddComponent<Crosshair>();
        HudText.Title(this, "Мячики", new Vector2(20f, 16f));
        _counter = HudText.Line(this, "", new Vector2(20f, 66f));
        HudText.Hint(this,
            "Зажми ЛКМ — сыпать мячики · Space — взрыв из 200 штук · C — убрать все · Tab — следующая сцена\n" +
            "Мячики живут 6–12 секунд и тают в последнюю секунду");
        _hudObjects = ObjectCount;

        for (int i = 0; i < 30; i++)
        {
            var position = new Vector2(Random.Shared.NextSingle() * ScreenWidth, Random.Shared.NextSingle() * ScreenHeight * 0.5f);
            SpawnBall(position, burst: false);
        }
    }

    protected override void OnUpdate(float dt)
    {
        // Текст меняем, только когда число изменилось: не создаём новую строку каждый кадр.
        int balls = ObjectCount - _hudObjects;
        if (balls != _shownCount)
        {
            _shownCount = balls;
            _counter.Text = $"Мячиков: {balls}";
        }

        if (Mouse.IsDown(MouseButton.Left) && Mouse.IsInsideScreen)
        {
            _spawnTimer += dt;
            Vector2 world = Mouse.GetWorldPosition(Camera);
            while (_spawnTimer >= SpawnInterval)
            {
                _spawnTimer -= SpawnInterval;
                SpawnBall(world, burst: false);
            }
        }
        else
        {
            _spawnTimer = 0f;
        }

        if (Keyboard.WasPressed(Key.Space))
        {
            var center = new Vector2(ScreenWidth / 2f, ScreenHeight / 3f);
            for (int i = 0; i < 200; i++)
                SpawnBall(center, burst: true);
        }

        if (Keyboard.WasPressed(Key.C))
        {
            _found.Clear();
            FindAllWithTag(BallTag, _found);
            foreach (var ball in _found)
                ball.Destroy();
        }
    }

    private void SpawnBall(Vector2 position, bool burst)
    {
        var random = Random.Shared;
        float size = 0.35f + random.NextSingle() * 0.65f;
        float angle = random.NextSingle() * MathF.Tau;
        float speed = burst ? 300f + random.NextSingle() * 700f : 50f + random.NextSingle() * 250f;
        var color = new Color(
            0.35f + random.NextSingle() * 0.65f,
            0.35f + random.NextSingle() * 0.65f,
            0.35f + random.NextSingle() * 0.65f);

        var ball = CreateGameObject("Ball");
        ball.Tag = BallTag;
        ball.Transform.Position = position;
        ball.Transform.Scale = new Vector2(size);
        ball.AddComponent(new SpriteRenderer { Texture = SandboxAssets.Circle, Color = color });
        ball.AddComponent(new Bouncer
        {
            Velocity = new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * speed,
            Radius = SandboxAssets.Circle.Width / 2f * size,
        });
        ball.AddComponent(new Lifetime { Seconds = 6f + random.NextSingle() * 6f });
    }
}
