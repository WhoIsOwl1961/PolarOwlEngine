using System.Numerics;
using Engine.Graphics;
using Engine.Scenes;

namespace Sandbox;

/// <summary>
/// Поле из тайлов вокруг объекта. Пример своего рисующего компонента:
/// один компонент рисует сотни спрайтов, а не сотни объектов по одному.
/// </summary>
public sealed class TileField : Component, IRenderable
{
    public Texture? Texture { get; set; }

    public float TileSize { get; set; } = 64f;

    /// <summary>Поле (2R+1)×(2R+1) тайлов.</summary>
    public int Radius { get; set; } = 12;

    public int Layer { get; set; } = -10;

    float IRenderable.SortKey => 0f;

    bool IRenderable.ScreenSpace => false;

    public void Render(SpriteBatch sprites)
    {
        if (Texture is null)
            return;

        Vector2 center = Transform.WorldPosition;
        float scale = TileSize / Texture.Width;
        var origin = new Vector2(Texture.Width / 2f, Texture.Height / 2f);
        var shade = new Color(0.88f, 0.88f, 0.92f);

        for (int y = -Radius; y <= Radius; y++)
        {
            for (int x = -Radius; x <= Radius; x++)
            {
                var tint = ((x + y) & 1) == 0 ? Color.White : shade;
                sprites.Draw(Texture, center + new Vector2(x, y) * TileSize, null, tint, 0f, origin, new Vector2(scale));
            }
        }
    }
}
