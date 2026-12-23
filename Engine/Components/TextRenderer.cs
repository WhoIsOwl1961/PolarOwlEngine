using System.Numerics;
using Engine.Graphics;
using Engine.Scenes;

namespace Engine.Components;

/*
 * Текст в позиции объекта: подписи, счёт, подсказки.
 * По умолчанию размер не зависит от масштаба объекта — подпись над увеличенным спрайтом остаётся читаемой.
 * Поворот объекта на текст не влияет.
 */
public sealed class TextRenderer : Component, IRenderable
{
    public string Text { get; set; } = "";

    /* Шрифт. null — встроенный шрифт движка (Content.DefaultFont). */
    public Font? Font { get; set; }

    /* Размер текста в пикселях. 0 — родной размер шрифта. */
    public float FontSize { get; set; }

    public Color Color { get; set; } = Color.White;

    /* Точка привязки блока текста: (0,0) — левый верхний угол, (0.5,0.5) — центр, (0.5,1) — низ по центру. */
    public Vector2 Pivot { get; set; } = Vector2.Zero;

    /* Выравнивание строк внутри блока. */
    public TextAlign Align { get; set; } = TextAlign.Left;

    /* Тень под текстом — читается на любом фоне. */
    public bool Shadow { get; set; }

    public Color ShadowColor { get; set; } = new(0f, 0f, 0f, 0.6f);

    /* Учитывать масштаб объекта (и его родителей). */
    public bool ScaleWithTransform { get; set; }

    public int Layer { get; set; }

    public int Order { get; set; }

    /* Рисовать в экранных координатах (интерфейс). */
    public bool ScreenSpace { get; set; }

    float IRenderable.SortKey => Order;

    public void Render(SpriteBatch sprites)
    {
        if (string.IsNullOrEmpty(Text))
            return;

        var font = Font ?? Game.Content.DefaultFont;
        float scale = FontSize > 0f ? FontSize / font.Size : 1f;
        if (ScaleWithTransform)
            scale *= Transform.WorldScale.X;

        Vector2 size = font.MeasureString(Text, scale);
        Vector2 position = Transform.WorldPosition - size * Pivot;
        if (ScreenSpace)
            position = new Vector2(MathF.Round(position.X), MathF.Round(position.Y)); // чёткие буквы

        if (Shadow)
        {
            float offset = MathF.Max(1f, MathF.Round(2f * scale));
            sprites.DrawString(font, Text, position + new Vector2(offset), ShadowColor, scale, Align);
        }
        sprites.DrawString(font, Text, position, Color, scale, Align);
    }
}
