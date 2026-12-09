using System.Numerics;
using Engine.Graphics;
using Engine.Input;
using Engine.Scenes;

namespace Sandbox;

/// <summary>Полоска выносливости в углу экрана (интерфейс, рисуется поверх мира).</summary>
public sealed class StaminaBar : Component, IRenderable
{
    public PlayerController? Player { get; set; }

    public Vector2 Position { get; set; } = new(20f, 20f);

    int IRenderable.Layer => 0;

    float IRenderable.SortKey => 0f;

    bool IRenderable.ScreenSpace => true;

    public void Render(SpriteBatch sprites)
    {
        if (Player is null)
            return;
        float stamina = Player.Stamina;
        sprites.DrawRect(Position, new Vector2(208f, 24f), Color.Black.WithAlpha(0.55f));
        sprites.DrawRect(Position + new Vector2(4f, 4f), new Vector2(200f * stamina, 16f),
            Color.Lerp(Color.Red, Color.Green, stamina));
    }
}

/// <summary>Прицел на месте курсора мыши.</summary>
public sealed class Crosshair : Component, IRenderable
{
    int IRenderable.Layer => 100;

    float IRenderable.SortKey => 0f;

    bool IRenderable.ScreenSpace => true;

    public void Render(SpriteBatch sprites)
    {
        if (!Mouse.IsInsideScreen)
            return;
        Vector2 cursor = Mouse.Position;
        var color = Mouse.IsDown(MouseButton.Left) ? Color.Gold : Color.White;
        sprites.DrawRect(cursor + new Vector2(-10f, -1f), new Vector2(20f, 2f), color);
        sprites.DrawRect(cursor + new Vector2(-1f, -10f), new Vector2(2f, 20f), color);
    }
}
