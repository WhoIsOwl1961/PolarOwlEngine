using System.Numerics;
using Engine;
using Engine.Graphics;
using Engine.Input;

namespace Sandbox;

/// <summary>
/// Тестовая сцена этапа 1: персонаж ходит по полю из тайлов, камера плавно едет за ним,
/// вокруг крутятся «монетки», в углу полоска выносливости.
/// Проверяет: окно, игровой цикл, ввод, загрузку PNG, спрайты, камеру, прозрачность.
/// </summary>
public sealed class SandboxGame : Game
{
    private const float TileSize = 64f;
    private const int FieldRadius = 12;   // поле (2R+1)×(2R+1) тайлов
    private const float WalkSpeed = 260f;
    private const float SprintSpeed = 480f;
    private const float PlayerScale = 4f; // пиксель-арт 16×16 → 64×64 на экране

    private readonly Camera2D _camera = new();

    private Texture _player = null!;
    private Texture _tile = null!;
    private Texture _coin = null!;

    private Vector2 _playerPosition;
    private Vector2 _playerPreviousPosition;
    private bool _facingLeft;
    private float _stamina = 1f;
    private float _statsTimer;

    public SandboxGame(GameConfig config) : base(config)
    {
    }

    // Позиция для отрисовки: плавно между двумя фиксированными шагами.
    private Vector2 RenderPlayerPosition => Vector2.Lerp(_playerPreviousPosition, _playerPosition, Time.Alpha);

    protected override void Load()
    {
        ClearColor = new Color(0.07f, 0.08f, 0.11f);

        // Первый запуск: покажет в консоли, какие клавиши приходят из BRUTAL и с какими кодами.
        Keyboard.DebugLog = true;

        _player = LoadOrFallback("Assets/player.png", () => Texture.CreateCircle(16, Color.Blue));
        _tile = LoadOrFallback("Assets/tile.png",
            () => Texture.CreateChecker(16, 2, Color.FromHex(0x2E4A3A), Color.FromHex(0x35563F)));
        _coin = Texture.CreateCircle(32, Color.White);

        Console.WriteLine("Управление: WASD или стрелки — ходить, Shift — бег, Q/E — зум, R — сброс зума, Esc — выход.");
    }

    protected override void FixedUpdate(float dt)
    {
        _playerPreviousPosition = _playerPosition;

        var direction = new Vector2(
            Keyboard.Axis(Key.A, Key.D) + Keyboard.Axis(Key.Left, Key.Right),
            Keyboard.Axis(Key.W, Key.S) + Keyboard.Axis(Key.Up, Key.Down));
        if (direction.LengthSquared() > 1f)
            direction = Vector2.Normalize(direction);

        bool moving = direction != Vector2.Zero;
        bool sprinting = moving && Keyboard.IsDown(Key.LeftShift) && _stamina > 0f;
        _stamina = sprinting
            ? MathF.Max(0f, _stamina - dt * 0.5f)
            : MathF.Min(1f, _stamina + dt * 0.25f);

        _playerPosition += direction * (sprinting ? SprintSpeed : WalkSpeed) * dt;

        float limit = FieldRadius * TileSize;
        _playerPosition = Vector2.Clamp(_playerPosition, new Vector2(-limit), new Vector2(limit));

        if (direction.X != 0f)
            _facingLeft = direction.X < 0f;
    }

    protected override void Update(float dt)
    {
        if (Keyboard.WasPressed(Key.Escape))
            Quit();

        if (Keyboard.IsDown(Key.Q))
            _camera.Zoom *= MathF.Exp(-dt);
        if (Keyboard.IsDown(Key.E))
            _camera.Zoom *= MathF.Exp(dt);
        if (Keyboard.WasPressed(Key.R))
            _camera.Zoom = 1f;
        _camera.Zoom = Math.Clamp(_camera.Zoom, 0.35f, 3f);

        // Камера догоняет игрока плавно и одинаково при любом FPS.
        _camera.Position = Vector2.Lerp(_camera.Position, RenderPlayerPosition, 1f - MathF.Exp(-8f * dt));

        _statsTimer += dt;
        if (_statsTimer >= 1f)
        {
            _statsTimer = 0f;
            Console.WriteLine($"FPS {Time.Fps:0} | спрайтов {Sprites.SpritesDrawn} | вызовов отрисовки {Sprites.DrawCalls}");
        }
    }

    protected override void Draw()
    {
        float t = (float)Time.TotalTime;

        Sprites.Begin(_camera);

        // Пол: одна текстура на все тайлы → один вызов отрисовки.
        float tileScale = TileSize / _tile.Width;
        var tileOrigin = new Vector2(_tile.Width / 2f, _tile.Height / 2f);
        for (int y = -FieldRadius; y <= FieldRadius; y++)
        {
            for (int x = -FieldRadius; x <= FieldRadius; x++)
            {
                var tint = ((x + y) & 1) == 0 ? Color.White : new Color(0.88f, 0.88f, 0.92f);
                Sprites.Draw(_tile, new Vector2(x, y) * TileSize, null, tint, 0f, tileOrigin, new Vector2(tileScale));
            }
        }

        // «Монетки» по кругу: поворот, масштаб и цвет меняются каждый кадр.
        const int coinCount = 12;
        var coinOrigin = new Vector2(_coin.Width / 2f, _coin.Height / 2f);
        for (int i = 0; i < coinCount; i++)
        {
            float angle = t * 0.6f + i * MathF.Tau / coinCount;
            var position = new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * 300f;
            float pulse = 0.7f + 0.15f * MathF.Sin(t * 4f + i);
            var color = Color.Lerp(Color.Gold, Color.Red, 0.5f + 0.5f * MathF.Sin(t + i));
            Sprites.Draw(_coin, position, null, color, t * 2f, coinOrigin, new Vector2(pulse, pulse * 0.6f));
        }

        // Персонаж: отражаем по горизонтали отрицательным масштабом, когда идёт влево.
        var playerScale = new Vector2(_facingLeft ? -PlayerScale : PlayerScale, PlayerScale);
        var playerOrigin = new Vector2(_player.Width / 2f, _player.Height / 2f);
        Sprites.Draw(_player, RenderPlayerPosition, null, Color.White, 0f, playerOrigin, playerScale);

        Sprites.End();

        // Интерфейс поверх мира: Begin() без камеры = экранные пиксели.
        Sprites.Begin();
        Sprites.DrawRect(new Vector2(20f, 20f), new Vector2(208f, 24f), Color.Black.WithAlpha(0.55f));
        Sprites.DrawRect(new Vector2(24f, 24f), new Vector2(200f * _stamina, 16f), Color.Lerp(Color.Red, Color.Green, _stamina));
        Sprites.End();
    }

    protected override void Unload()
    {
        _player.Dispose();
        _tile.Dispose();
        _coin.Dispose();
    }

    private static Texture LoadOrFallback(string relativePath, Func<Texture> fallback)
    {
        try
        {
            return Texture.Load(ContentPath.Get(relativePath), pixelArt: true);
        }
        catch (Exception e)
        {
            Console.WriteLine($"[Assets] {relativePath}: {e.Message} Беру запасную текстуру.");
            return fallback();
        }
    }
}
