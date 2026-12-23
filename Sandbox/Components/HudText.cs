using System.Numerics;
using Engine.Components;
using Engine.Graphics;
using Engine.Scenes;

namespace Sandbox;

/* Готовые надписи для интерфейса сцен: заголовок, подсказка внизу, подпись в мире. */
public static class HudText
{
    /* Крупный заголовок в экранных координатах. */
    public static TextRenderer Title(Scene scene, string text, Vector2 position)
    {
        var title = scene.CreateGameObject("Title");
        title.Transform.Position = position;
        return title.AddComponent(new TextRenderer
        {
            Text = text,
            Font = scene.Game.Content.DefaultFontLarge,
            ScreenSpace = true,
            Shadow = true,
        });
    }

    /* Строка в экранных координатах обычным шрифтом. */
    public static TextRenderer Line(Scene scene, string text, Vector2 position)
    {
        var line = scene.CreateGameObject("Text");
        line.Transform.Position = position;
        return line.AddComponent(new TextRenderer { Text = text, ScreenSpace = true, Shadow = true });
    }

    /* Подсказка по управлению в левом нижнем углу экрана. */
    public static TextRenderer Hint(Scene scene, string text)
    {
        var hint = scene.CreateGameObject("Hint");
        hint.Transform.Position = new Vector2(20f, scene.ScreenHeight - 16f);
        return hint.AddComponent(new TextRenderer
        {
            Text = text,
            ScreenSpace = true,
            Shadow = true,
            Pivot = new Vector2(0f, 1f),
            Color = new Color(1f, 1f, 1f, 0.85f),
        });
    }

    /* Подпись в мире: над объектом или местом на карте. */
    public static TextRenderer WorldLabel(Scene scene, string text, Vector2 position, GameObject? parent = null)
    {
        var label = scene.CreateGameObject("Label", parent);
        label.Transform.Position = position;
        return label.AddComponent(new TextRenderer
        {
            Text = text,
            Pivot = new Vector2(0.5f, 1f),
            Align = TextAlign.Center,
            Shadow = true,
            Layer = 20,
        });
    }
}
