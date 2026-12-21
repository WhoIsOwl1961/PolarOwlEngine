using System.Numerics;
using Engine.Components;
using Engine.Graphics;
using Engine.Input;
using Engine.Scenes;
using Engine.UI;

namespace Sandbox;

/// <summary>
/// Сцена «Площадка»: персонаж с тенью и спутником (иерархия), кольцо монеток
/// (родитель вращается — дети летают по кругу), камера следует за игроком, метки мышью,
/// кнопки интерфейса сцены и сохранение в слот (F5 / F9).
/// </summary>
public sealed class PlaygroundScene : Scene
{
    private const float TileSize = 64f;
    private const int FieldRadius = 12;
    private const int MaxMarkers = 500;
    private const float MarkerPickRadius = 48f;
    private const string MarkerTag = "Marker";

    private const string SaveSlot = "playground";

    private readonly List<GameObject> _found = new();
    private GameObject? _companionOrbit;
    private GameObject _player = null!;
    private TextRenderer _nameLabel = null!;
    private TextRenderer _status = null!;
    private float _statusTimer;

    protected override void OnLoad()
    {
        Game.ClearColor = new Color(0.07f, 0.08f, 0.11f);

        var field = CreateGameObject("Field");
        field.AddComponent(new TileField { Texture = SandboxAssets.Tile, TileSize = TileSize, Radius = FieldRadius });

        // Кольцо монеток: вращается родитель, а монетки-дети летают по кругу сами.
        var ring = CreateGameObject("CoinRing");
        ring.AddComponent(new Rotator { Speed = 0.6f });
        const int coinCount = 12;
        for (int i = 0; i < coinCount; i++)
        {
            float angle = i * MathF.Tau / coinCount;
            var coin = CreateGameObject($"Coin {i + 1}", ring);
            coin.Tag = "Coin";
            coin.Transform.Position = new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * 300f;
            coin.AddComponent(new SpriteRenderer { Texture = SandboxAssets.Circle, Layer = 1 });
            coin.AddComponent(new Rotator { Speed = 2f });
            coin.AddComponent(new Pulse { BaseScale = new Vector2(0.7f, 0.42f), Phase = i });
            coin.AddComponent(new ColorCycle { From = Color.Gold, To = Color.Red, Phase = i });
        }

        // Игрок. Масштаб ×4: пиксель-арт 16×16 становится 64×64.
        var player = _player = CreateGameObject("Player");
        player.Transform.Scale = new Vector2(4f);
        player.AddComponent(new SpriteRenderer { Texture = SandboxAssets.Player, Layer = 2 });
        var controller = player.AddComponent(new PlayerController { Limit = FieldRadius * TileSize });

        // Тень — дочерний объект: ходит за игроком сама. Координаты — в пикселях игрока (×4).
        var shadow = CreateGameObject("Shadow", player);
        shadow.Transform.Position = new Vector2(0f, 7f);
        shadow.Transform.Scale = new Vector2(0.4f, 0.12f);
        shadow.AddComponent(new SpriteRenderer
        {
            Texture = SandboxAssets.Circle,
            Color = Color.Black.WithAlpha(0.35f),
            Layer = 1,
            Order = -1,
        });

        // Спутник: «орбита» вращается вместе с игроком и сама по себе, спутник — её ребёнок.
        _companionOrbit = CreateGameObject("CompanionOrbit", player);
        _companionOrbit.AddComponent(new Rotator { Speed = 2.5f });
        var companion = CreateGameObject("Companion", _companionOrbit);
        companion.Transform.Position = new Vector2(18f, 0f);
        companion.Transform.Scale = new Vector2(0.12f);
        companion.AddComponent(new SpriteRenderer { Texture = SandboxAssets.Circle, Color = Color.FromHex(0x5FD3F3), Layer = 3 });

        // Подпись над игроком — тоже дочерний объект. Координаты в пикселях игрока (×4).
        _nameLabel = HudText.WorldLabel(this, ((SandboxGame)Game).PlayerName, new Vector2(0f, -10f), parent: player);

        var cameraRig = CreateGameObject("Camera");
        cameraRig.AddComponent(new CameraFollow { Target = player.Transform });

        var hud = CreateGameObject("HUD");
        hud.AddComponent(new StaminaBar { Player = controller });
        hud.AddComponent<Crosshair>();

        HudText.Title(this, "Площадка", new Vector2(20f, 52f));
        _status = HudText.Line(this, "", new Vector2(20f, 104f));
        HudText.Hint(this,
            "WASD — ходить · Shift — бег · колесо или Q/E — зум · R — сброс зума · F5 — сохранить, F9 — загрузить\n" +
            "ЛКМ — метка · ПКМ — убрать ближайшую · C — убрать все · H — спутник · Esc — меню · Tab — следующая сцена");

        // Интерфейс сцены: клик по кнопке не ставит метку — сцена проверяет Mouse.IsOverUI.
        var buttons = UI.Add(new StackPanel
        {
            Anchor = new Vector2(1f, 0f),
            Pivot = new Vector2(1f, 0f),
            Position = new Vector2(-20f, 140f),
            Orientation = Orientation.Horizontal,
            Spacing = 8f,
        });
        buttons.Add(new Button("Сохранить (F5)", SaveProgress));
        buttons.Add(new Button("Загрузить (F9)", LoadProgress));
        buttons.Add(new Button("Убрать метки", ClearMarkers));
    }

    /// <summary>Что сохраняем: обычный класс со свойствами — движок сам превратит его в JSON.</summary>
    private sealed class PlaygroundSave
    {
        public Vector2 Player { get; set; }
        public float Zoom { get; set; } = 1f;
        public List<Vector2> Markers { get; set; } = new();
        public DateTime SavedAt { get; set; }
    }

    private void SaveProgress()
    {
        FindMarkers();
        var save = new PlaygroundSave
        {
            Player = _player.Transform.Position,
            Zoom = Camera.Zoom,
            Markers = _found.Select(marker => marker.Transform.Position).ToList(),
            SavedAt = DateTime.Now,
        };
        Game.Saves.Save(SaveSlot, save);
        ShowStatus($"Сохранено: {save.Markers.Count} меток → {Game.Saves.GetPath(SaveSlot)}");
    }

    private void LoadProgress()
    {
        if (!Game.Saves.TryLoad(SaveSlot, out PlaygroundSave? save) || save is null)
        {
            ShowStatus("Сохранения пока нет — нажми F5.");
            return;
        }
        ClearMarkers();
        _player.Transform.Position = save.Player;
        Camera.Zoom = save.Zoom;
        foreach (var position in save.Markers.Take(MaxMarkers))
            CreateMarker(position);
        ShowStatus($"Загружено сохранение от {save.SavedAt:HH:mm:ss}: {save.Markers.Count} меток.");
        Game.Audio.Play(SandboxAssets.Coin, 0.7f);
    }

    private void ClearMarkers()
    {
        FindMarkers();
        foreach (var marker in _found)
            marker.Destroy();
    }

    private void ShowStatus(string text)
    {
        _status.Text = text;
        _statusTimer = 4f;
        Console.WriteLine(text);
    }

    protected override void OnUpdate(float dt)
    {
        if (Mouse.ScrollDelta != 0f)
            Camera.Zoom *= MathF.Pow(1.15f, Mouse.ScrollDelta);
        if (Keyboard.IsDown(Key.Q))
            Camera.Zoom *= MathF.Exp(-dt);
        if (Keyboard.IsDown(Key.E))
            Camera.Zoom *= MathF.Exp(dt);
        if (Keyboard.WasPressed(Key.R))
            Camera.Zoom = 1f;
        Camera.Zoom = Math.Clamp(Camera.Zoom, 0.35f, 3f);

        // Выключенный объект не обновляется и не рисуется — вместе со всеми детьми.
        if (Keyboard.WasPressed(Key.H) && _companionOrbit is not null)
            _companionOrbit.IsActive = !_companionOrbit.IsActive;

        if (Keyboard.WasPressed(Key.F5))
            SaveProgress();
        if (Keyboard.WasPressed(Key.F9))
            LoadProgress();

        _nameLabel.Text = ((SandboxGame)Game).PlayerName;
        if (_statusTimer > 0f)
        {
            _statusTimer -= dt;
            if (_statusTimer <= 0f)
                _status.Text = "";
        }

        UpdateMarkers();
    }

    private void UpdateMarkers()
    {
        if (Keyboard.WasPressed(Key.C))
            ClearMarkers();

        // Курсор над кнопкой интерфейса — клик принадлежит кнопке, а не миру.
        if (!Mouse.IsInsideScreen || Mouse.IsOverUI)
            return;

        Vector2 world = Mouse.GetWorldPosition(Camera);

        if (Mouse.WasPressed(MouseButton.Left))
        {
            FindMarkers();
            if (_found.Count < MaxMarkers)
            {
                CreateMarker(world);
                // Панорама по положению на экране, высота чуть случайная — звук не «приедается».
                float pan = Mouse.Position.X / ScreenWidth * 2f - 1f;
                Game.Audio.Play(SandboxAssets.Pop, 0.7f, 0.9f + Random.Shared.NextSingle() * 0.25f, pan * 0.7f);
            }
        }

        if (Mouse.WasPressed(MouseButton.Right))
        {
            FindMarkers();
            GameObject? nearest = null;
            float best = MarkerPickRadius * MarkerPickRadius;
            foreach (var marker in _found)
            {
                float distance = Vector2.DistanceSquared(marker.Transform.WorldPosition, world);
                if (distance < best)
                {
                    best = distance;
                    nearest = marker;
                }
            }
            nearest?.Destroy();
        }
    }

    private void FindMarkers()
    {
        _found.Clear();
        FindAllWithTag(MarkerTag, _found);
    }

    private void CreateMarker(Vector2 position)
    {
        var marker = CreateGameObject("Marker");
        marker.Tag = MarkerTag;
        marker.Transform.Position = position;
        marker.AddComponent(new SpriteRenderer { Texture = SandboxAssets.Circle, Color = Color.FromHex(0x5FD3F3, 0.85f) });
        marker.AddComponent(new Pulse { BaseScale = new Vector2(0.5f), Amount = 0.16f, Speed = 5f, Phase = position.X });
    }
}
