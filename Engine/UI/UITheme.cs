using Engine.Audio;
using Engine.Graphics;

namespace Engine.UI;

/// <summary>
/// Внешний вид интерфейса: шрифт, цвета, скругление, звук нажатия.
/// UITheme.Default — общая тема всех холстов; своя — canvas.Theme = new UITheme { ... }.
/// </summary>
public sealed class UITheme
{
    /// <summary>Общая тема по умолчанию. Можно менять её свойства прямо в Load игры.</summary>
    public static UITheme Default { get; } = new();

    /// <summary>Шрифт (null — встроенный шрифт движка 20 px).</summary>
    public Font? Font { get; set; }

    public Color Text { get; set; } = Color.FromHex(0xE9EDF5);

    /// <summary>Приглушённый текст: подсказки, выключенные элементы.</summary>
    public Color TextMuted { get; set; } = Color.FromHex(0x8C94A6);

    public Color Panel { get; set; } = Color.FromHex(0x1B1F2A, 0.96f);

    public Color Button { get; set; } = Color.FromHex(0x2D3446);

    public Color ButtonHover { get; set; } = Color.FromHex(0x3A4560);

    public Color ButtonPressed { get; set; } = Color.FromHex(0x232838);

    public Color Disabled { get; set; } = Color.FromHex(0x262A33);

    /// <summary>Акцент: заполнение ползунка, включённый переключатель, рамка активного поля.</summary>
    public Color Accent { get; set; } = Color.FromHex(0x5B8CFF);

    /// <summary>Фон полосок (ползунок, прогресс, выключенный переключатель).</summary>
    public Color Track { get; set; } = Color.FromHex(0x11141B);

    /// <summary>Фон поля ввода.</summary>
    public Color Field { get; set; } = Color.FromHex(0x10131A);

    /// <summary>Радиус скругления панелей и кнопок в пикселях.</summary>
    public float CornerRadius { get; set; } = 8f;

    /// <summary>Звук нажатия кнопок и переключателей (null — без звука).</summary>
    public SoundEffect? ClickSound { get; set; }

    /// <summary>Громкость звука нажатия 0..1.</summary>
    public float ClickVolume { get; set; } = 0.6f;
}
