using System.Numerics;
using Engine;
using Engine.Components;
using Engine.Graphics;
using Engine.Scenes;

namespace Sandbox;

/// <summary>
/// Сцена «Деревня»: тайловая карта из строк, анимированная вода, персонаж с анимациями
/// ходьбы, столкновения со стенами, подписи на карте, камера не выходит за край уровня.
/// </summary>
public sealed class VillageScene : Scene
{
    private const float TileSize = 48f; // тайлы 16×16, увеличенные в 3 раза

    // Номера тайлов в tileset.png.
    private const int Grass = 0, Flowers = 1, Path = 2, Wall = 3, Water = 4, WaterAlt = 5, Floor = 6, Bush = 7;

    private static readonly string[] Map =
    [
        "##############################",
        "#..,.....=====.........,.....#",
        "#.,..***.=...=..~~~~~.....,..#",
        "#....*.*.=...=..~~~~~~.......#",
        "#........=...=...~~~~........#",
        "#..,.....=...=========.......#",
        "#........=..........=....,...#",
        "#===========.###.#..=........#",
        "#....,.....=.#__.#..=..***...#",
        "#..........=.#__.#..=..*.*...#",
        "#..***.....=.##_##..=........#",
        "#..*.*.....=...=....=....,...#",
        "#..........=====....=........#",
        "#...,...............=.....~~~#",
        "#.......~~~.........=....~~~~#",
        "#......~~~~~........=....~~~~#",
        "#.......~~..........=........#",
        "##############################",
    ];

    private static readonly Dictionary<char, int> Legend = new()
    {
        ['.'] = Grass,
        [','] = Flowers,
        ['='] = Path,
        ['#'] = Wall,
        ['~'] = Water,
        ['_'] = Floor,
        ['*'] = Bush,
    };

    private static readonly string[] TileNames = ["трава", "цветы", "тропинка", "стена", "вода", "вода", "пол", "куст"];

    private Tilemap _map = null!;
    private GameObject _hero = null!;
    private TextRenderer _cellInfo = null!;
    private (int X, int Y) _lastCell = (-1, -1);

    protected override void OnLoad()
    {
        Game.ClearColor = new Color(0.05f, 0.06f, 0.05f);

        // Карта: рисуется только видимая часть, вода переливается двумя кадрами.
        var mapObject = CreateGameObject("Map");
        _map = mapObject.AddComponent(new Tilemap { Tileset = SandboxAssets.Tiles, TileSize = TileSize });
        _map.LoadFromStrings(Map, Legend);
        _map.AnimateTile(Water, [Water, WaterAlt], fps: 2f);

        // Персонаж: спрайт + аниматор + ходьба по карте.
        _hero = CreateGameObject("Hero");
        _hero.Transform.Position = _map.CellToWorld(5, 7);
        _hero.Transform.Scale = new Vector2(3f);
        _hero.AddComponent(new SpriteRenderer { Layer = 5, SortByY = true });
        _hero.AddComponent(new SpriteAnimator { Sheet = SandboxAssets.Hero })
            .Add("idle", [0, 0, 0, 0, 1, 0, 0, 2], fps: 4f)
            .Add("walk", [4, 5, 6, 7], fps: 10f);
        var walker = _hero.AddComponent(new TileWalker { Map = _map });
        walker.SolidTiles.UnionWith([Wall, Water, Bush]);
        HudText.WorldLabel(this, "Колобок", new Vector2(0f, -10f), parent: _hero);

        // Подписи на карте.
        HudText.WorldLabel(this, "Дом", _map.CellToWorld(15, 7) - new Vector2(0f, TileSize * 0.6f));
        HudText.WorldLabel(this, "Пруд", _map.CellToWorld(18, 2) - new Vector2(0f, TileSize * 0.6f));
        HudText.WorldLabel(this, "Сад", _map.CellToWorld(6, 2) - new Vector2(0f, TileSize * 0.6f));

        // Камера: за героем, но не дальше краёв карты.
        var cameraRig = CreateGameObject("Camera");
        cameraRig.AddComponent(new CameraFollow
        {
            Target = _hero.Transform,
            Bounds = new RectF(0f, 0f, _map.Width * TileSize, _map.Height * TileSize),
        });

        HudText.Title(this, "Деревня", new Vector2(20f, 16f));
        _cellInfo = HudText.Line(this, "", new Vector2(20f, 66f));
        HudText.Hint(this, "WASD — ходить · стены, вода и кусты непроходимы · Tab — следующая сцена");
    }

    protected override void OnUpdate(float dt)
    {
        // Обновляем надпись только при переходе в другую клетку.
        var cell = _map.WorldToCell(_hero.Transform.WorldPosition);
        if (cell == _lastCell)
            return;
        _lastCell = cell;
        int tile = _map.GetTile(cell.X, cell.Y);
        string name = tile >= 0 && tile < TileNames.Length ? TileNames[tile] : "—";
        _cellInfo.Text = $"Клетка ({cell.X}, {cell.Y}) · {name}";
    }
}
