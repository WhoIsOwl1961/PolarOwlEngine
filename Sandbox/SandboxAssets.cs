using Engine;
using Engine.Audio;
using Engine.Graphics;

namespace Sandbox;

/// <summary>
/// Общие ресурсы песочницы. Загружаются через менеджер ресурсов (Content) один раз,
/// освобождаются движком автоматически при закрытии игры.
/// </summary>
public static class SandboxAssets
{
    public static Texture Player { get; private set; } = null!;

    public static Texture Tile { get; private set; } = null!;

    /// <summary>Белый круг: тонируется в любой цвет.</summary>
    public static Texture Circle { get; private set; } = null!;

    /// <summary>Персонаж: кадры 0–3 — стоит, 4–7 — идёт (16×16).</summary>
    public static SpriteSheet Hero { get; private set; } = null!;

    /// <summary>Тайлы деревни 16×16: трава, цветы, тропинка, стена, вода (2 кадра), пол, куст.</summary>
    public static SpriteSheet Tiles { get; private set; } = null!;

    // Звуки (Assets/Sounds, синтезированы для песочницы).
    public static SoundEffect Click { get; private set; } = null!;

    public static SoundEffect Pop { get; private set; } = null!;

    public static SoundEffect Hit { get; private set; } = null!;

    public static SoundEffect Boom { get; private set; } = null!;

    public static SoundEffect Coin { get; private set; } = null!;

    public static SoundEffect Music { get; private set; } = null!;

    public static void Load(ContentManager content)
    {
        Click = content.LoadSound("Sounds/click.wav");
        Pop = content.LoadSound("Sounds/pop.wav");
        Hit = content.LoadSound("Sounds/hit.wav");
        Boom = content.LoadSound("Sounds/boom.wav");
        Coin = content.LoadSound("Sounds/coin.wav");
        Music = content.LoadSound("Sounds/music.wav");

        Player = content.LoadTexture("player.png", pixelArt: true);
        Tile = content.LoadTexture("tile.png", pixelArt: true);
        Circle = content.GetOrCreate("circle", () => Texture.CreateCircle(32, Color.White));
        Hero = content.LoadSpriteSheet("hero_sheet.png", 16, 16);
        Tiles = content.LoadSpriteSheet("tileset.png", 16, 16);
    }
}
