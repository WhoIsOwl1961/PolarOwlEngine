using System.Numerics;
using Engine.Components;
using Engine.Graphics;
using Engine.Scenes;

namespace Sandbox;

/// <summary>Готовые надписи для интерфейса сцен: заголовок, подсказка внизу, подпись в мире.</summary>
public static class HudText
{
    /// <summary>Крупный заголовок в экранных координатах.</summary>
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

    /// <summary>Строка в экранных координатах обычным шрифтом.</summary>
    public static TextRenderer Line(Scene scene, string text, Vector2 position)
    {
        var line = scene.CreateGameObject("Text");
        line.Transform.Position = position;
        return line.AddComponent(new TextRenderer { Text = text, ScreenSpace = true, Shadow = true });
    }

    /// <summary>Подсказка по управлению в левом нижнем углу экрана.</summary>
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

    /// <summary>Подпись в мире: над объектом или местом на карте.</summary>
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
