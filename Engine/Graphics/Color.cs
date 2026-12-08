namespace Engine.Graphics;

/// <summary>
/// Цвет: компоненты от 0 до 1 (красный, зелёный, синий, прозрачность).
/// </summary>
public readonly record struct Color(float R, float G, float B, float A = 1f)
{
    public static Color White => new(1f, 1f, 1f);
    public static Color Black => new(0f, 0f, 0f);
    public static Color Transparent => new(0f, 0f, 0f, 0f);
    public static Color Red => new(0.9f, 0.25f, 0.25f);
    public static Color Green => new(0.35f, 0.8f, 0.35f);
    public static Color Blue => new(0.3f, 0.5f, 0.95f);
    public static Color Gold => new(1f, 0.8f, 0.25f);

    /// <summary>Из байтов 0..255.</summary>
    public static Color FromBytes(byte r, byte g, byte b, byte a = 255) =>
        new(r / 255f, g / 255f, b / 255f, a / 255f);

    /// <summary>Из записи 0xRRGGBB, например Color.FromHex(0x3A7BD5).</summary>
    public static Color FromHex(uint rgb, float alpha = 1f) =>
        new(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f, alpha);

    public Color WithAlpha(float alpha) => this with { A = alpha };

    /// <summary>Плавный переход от a к b (t от 0 до 1).</summary>
    public static Color Lerp(Color a, Color b, float t) => new(
        a.R + (b.R - a.R) * t,
        a.G + (b.G - a.G) * t,
        a.B + (b.B - a.B) * t,
        a.A + (b.A - a.A) * t);
}
