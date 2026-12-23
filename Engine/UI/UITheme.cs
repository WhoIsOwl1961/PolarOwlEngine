using Engine.Audio;
using Engine.Graphics;

namespace Engine.UI;

/*
 * Внешний вид интерфейса: шрифт, цвета, скругление, звук нажатия.
 * UITheme.Default — общая тема всех холстов; своя — canvas.Theme = new UITheme { ... }.
 */
public sealed class UITheme
{
    /* Общая тема по умолчанию. Можно менять её свойства прямо в Load игры. */
    public static UITheme Default { get; } = new();

    /* Шрифт (null — встроенный шрифт движка 20 px). */
    public Font? Font { get; set; }

    public Color Text { get; set; } = Color.FromHex(0xE9EDF5);

    /* Приглушённый текст: подсказки, выключенные элементы. */
    public Color TextMuted { get; set; } = Color.FromHex(0x8C94A6);

    public Color Panel { get; set; } = Color.FromHex(0x1B1F2A, 0.96f);

    public Color Button { get; set; } = Color.FromHex(0x2D3446);

    public Color ButtonHover { get; set; } = Color.FromHex(0x3A4560);

    public Color ButtonPressed { get; set; } = Color.FromHex(0x232838);

    public Color Disabled { get; set; } = Color.FromHex(0x262A33);

    /* Акцент: заполнение ползунка, включённый переключатель, рамка активного поля. */
    public Color Accent { get; set; } = Color.FromHex(0x5B8CFF);

    /* Фон полосок (ползунок, прогресс, выключенный переключатель). */
    public Color Track { get; set; } = Color.FromHex(0x11141B);

    /* Фон поля ввода. */
    public Color Field { get; set; } = Color.FromHex(0x10131A);

    /* Радиус скругления панелей и кнопок в пикселях. */
    public float CornerRadius { get; set; } = 8f;

    /* Звук нажатия кнопок и переключателей (null — без звука). */
    public SoundEffect? ClickSound { get; set; }

    /* Громкость звука нажатия 0..1. */
    public float ClickVolume { get; set; } = 0.6f;
}
