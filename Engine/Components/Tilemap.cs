using System.Text.Json.Nodes;
using Engine.Serialization;
using System.Numerics;
using Engine.Graphics;
using Engine.Scenes;

namespace Engine.Components;

/// <summary>
/// Карта из клеток (тайлов). Каждая клетка — номер кадра в атласе Tileset, -1 — пусто.
/// Рисует только клетки, попавшие на экран, поэтому карта может быть очень большой.
/// Позиция объекта — левый верхний угол клетки (0, 0). Поворот и масштаб объекта не учитываются.
/// </summary>
public sealed class Tilemap : Component, IRenderable, ICustomSerialization
{
    public const int Empty = -1;

    private readonly Dictionary<int, TileAnimation> _animations = new();
    private int[] _tiles = [];

    /// <summary>Атлас с картинками клеток.</summary>
    public SpriteSheet? Tileset { get; set; }

    /// <summary>Размер клетки в мире (пиксели).</summary>
    public float TileSize { get; set; } = 32f;

    public int Width { get; private set; }

    public int Height { get; private set; }

    public Color Color { get; set; } = Color.White;

    public int Layer { get; set; } = -10;

    float IRenderable.SortKey => 0f;

    bool IRenderable.ScreenSpace => false;

    /// <summary>Задать размер карты (все клетки станут пустыми).</summary>
    public void Resize(int width, int height)
    {
        if (width < 0 || height < 0)
            throw new ArgumentOutOfRangeException(nameof(width), "Размер карты не может быть отрицательным.");
        Width = width;
        Height = height;
        _tiles = new int[width * height];
        Array.Fill(_tiles, Empty);
    }

    public bool InBounds(int x, int y) => x >= 0 && y >= 0 && x < Width && y < Height;

    /// <summary>Номер тайла в клетке или -1 (пусто или за картой).</summary>
    public int GetTile(int x, int y) => InBounds(x, y) ? _tiles[y * Width + x] : Empty;

    public void SetTile(int x, int y, int tile)
    {
        if (InBounds(x, y))
            _tiles[y * Width + x] = tile;
    }

    public void Fill(int tile) => Array.Fill(_tiles, tile);

    /// <summary>
    /// Заполнить карту из строк-рисунка: каждый символ — клетка, legend переводит символ в номер тайла.
    /// Символы, которых нет в legend, становятся пустыми клетками.
    /// </summary>
    public void LoadFromStrings(IReadOnlyList<string> rows, IReadOnlyDictionary<char, int> legend)
    {
        int width = 0;
        foreach (var row in rows)
            width = Math.Max(width, row.Length);

        Resize(width, rows.Count);
        for (int y = 0; y < rows.Count; y++)
        {
            for (int x = 0; x < rows[y].Length; x++)
                SetTile(x, y, legend.TryGetValue(rows[y][x], out var tile) ? tile : Empty);
        }
    }

    /// <summary>Анимированный тайл: везде, где стоит tile, кадры будут сменяться по списку frames.</summary>
    public void AnimateTile(int tile, int[] frames, float fps)
    {
        if (frames.Length == 0 || fps <= 0f)
            throw new ArgumentException("Нужен хотя бы один кадр и скорость больше нуля.");
        _animations[tile] = new TileAnimation(frames, fps);
    }

    void ICustomSerialization.SaveData(JsonObject data)
    {
        data["width"] = Width;
        data["height"] = Height;
        data["tiles"] = new JsonArray(_tiles.Select(t => (JsonNode?)t).ToArray());
        if (_animations.Count > 0)
        {
            var animations = new JsonArray();
            foreach (var (tile, animation) in _animations)
            {
                animations.Add(new JsonObject
                {
                    ["tile"] = tile,
                    ["frames"] = new JsonArray(animation.Frames.Select(f => (JsonNode?)f).ToArray()),
                    ["fps"] = animation.Fps,
                });
            }
            data["tileAnimations"] = animations;
        }
    }

    void ICustomSerialization.LoadData(JsonObject data)
    {
        int width = data["width"]?.GetValue<int>() ?? 0;
        int height = data["height"]?.GetValue<int>() ?? 0;
        Resize(width, height);
        if (data["tiles"] is JsonArray tiles)
        {
            for (int i = 0; i < tiles.Count && i < _tiles.Length; i++)
                _tiles[i] = tiles[i]?.GetValue<int>() ?? Empty;
        }
        if (data["tileAnimations"] is JsonArray animations)
        {
            foreach (var node in animations)
            {
                if (node is not JsonObject animation)
                    continue;
                int[] frames = (animation["frames"] as JsonArray)?.Select(f => f!.GetValue<int>()).ToArray() ?? [];
                float fps = animation["fps"]?.GetValue<float>() ?? 4f;
                if (frames.Length > 0 && fps > 0f)
                    AnimateTile(animation["tile"]?.GetValue<int>() ?? 0, frames, fps);
            }
        }
    }

    /// <summary>Клетка, в которой находится точка мира.</summary>
    public (int X, int Y) WorldToCell(Vector2 world)
    {
        Vector2 local = (world - Transform.WorldPosition) / TileSize;
        return ((int)MathF.Floor(local.X), (int)MathF.Floor(local.Y));
    }

    /// <summary>Центр клетки в мире.</summary>
    public Vector2 CellToWorld(int x, int y) =>
        Transform.WorldPosition + new Vector2((x + 0.5f) * TileSize, (y + 0.5f) * TileSize);

    /// <summary>Тайл в точке мира (-1, если пусто или за картой).</summary>
    public int GetTileAt(Vector2 world)
    {
        var (x, y) = WorldToCell(world);
        return GetTile(x, y);
    }

    public void Render(SpriteBatch sprites)
    {
        if (Tileset is null || Width == 0 || Height == 0)
            return;

        // Только клетки внутри видимой области.
        Vector2 origin = Transform.WorldPosition;
        RectF view = sprites.ViewBounds;
        int x0 = Math.Max(0, (int)MathF.Floor((view.Left - origin.X) / TileSize));
        int y0 = Math.Max(0, (int)MathF.Floor((view.Top - origin.Y) / TileSize));
        int x1 = Math.Min(Width - 1, (int)MathF.Floor((view.Right - origin.X) / TileSize));
        int y1 = Math.Min(Height - 1, (int)MathF.Floor((view.Bottom - origin.Y) / TileSize));

        float time = (float)Time.TotalTime;
        var texture = Tileset.Texture;

        for (int y = y0; y <= y1; y++)
        {
            for (int x = x0; x <= x1; x++)
            {
                int tile = _tiles[y * Width + x];
                if (tile < 0)
                    continue;
                if (_animations.Count > 0 && _animations.TryGetValue(tile, out var animation))
                    tile = animation.FrameAt(time);
                if (tile >= Tileset.FrameCount)
                    continue;

                RectInt source = Tileset[tile];
                var scale = new Vector2(TileSize / source.Width, TileSize / source.Height);
                sprites.Draw(texture, origin + new Vector2(x * TileSize, y * TileSize), source, Color, 0f, Vector2.Zero, scale);
            }
        }
    }

    private readonly record struct TileAnimation(int[] Frames, float Fps)
    {
        public int FrameAt(float time) => Frames[(int)(time * Fps) % Frames.Length];
    }
}
