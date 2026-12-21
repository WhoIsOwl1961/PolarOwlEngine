using System.Numerics;
using Engine.Graphics;

namespace Engine.Boot;

/// <summary>Фирменная заставка движка: взгляд, сова, вращающаяся опора и подпись.</summary>
internal sealed class PolarOwlSplash : IDisposable
{
    internal const float Duration = 2.45f;
    private const int OwlWidth = 24;
    private const int OwlHeight = 28;
    private const int GearSize = 42;
    private const int GearDetail = 4;
    private const int CaptionWidth = 240;

    private readonly Texture _owl;
    private readonly Texture _eyes;
    private readonly Texture _gear;
    private readonly Texture _caption;
    private readonly int _captionDetail;

    public PolarOwlSplash(int width, int height)
    {
        _owl = MakeOwl(eyesOnly: false);
        try
        {
            _eyes = MakeOwl(eyesOnly: true);
            try
            {
                _gear = MakeGear();
                try
                {
                    _captionDetail = MathF.Min(width / 480f, height / 270f) >= 1.5f ? 2 : 1;
                    _caption = LoadCaption(_captionDetail);
                }
                catch { _gear.Dispose(); throw; }
            }
            catch { _eyes.Dispose(); throw; }
        }
        catch { _owl.Dispose(); throw; }
    }

    public void Draw(SpriteBatch sprites, int width, int height, float time)
    {
        float fade = 1f - Ease(time, Duration - 0.27f, Duration);
        var background = new Color(0.028f * fade, 0.044f * fade, 0.071f * fade, 1f);
        sprites.DrawRect(Vector2.Zero, new Vector2(width, height), background);

        float fit = MathF.Min(width / 480f, height / 270f);
        // В обычном разрешении пиксели совы целые; в совсем маленьком окне композиция всё равно помещается.
        float cell = fit < 0.5f ? 3f * fit : MathF.Max(1f, MathF.Round(3f * fit));
        var center = new Vector2(MathF.Round(width / 2f), MathF.Round(height / 2f - 19f * fit));
        var owlTop = center - new Vector2(OwlWidth * cell / 2f, 22f * cell);
        var gearCenter = center + new Vector2(0f, 16f * cell);
        float bodyAlpha = Ease(time, 0.23f, 0.72f) * fade;
        float eyesAlpha = Ease(time, 0.04f, 0.20f) * fade;
        float captionAlpha = Ease(time, 0.62f, 0.93f) * fade;

        // Сова остаётся на месте. Грань, задняя плоскость и зубья вращаются как одна деталь.
        float angle = (time - 0.23f) * 0.95f;
        var gearOrigin = new Vector2(GearSize * GearDetail / 2f);
        var gearScale = new Vector2(cell * 0.73f / GearDetail);
        var depth = new Vector2(MathF.Round(cell * 0.83f), MathF.Round(cell * 0.73f));
        sprites.Draw(_gear, gearCenter + depth, null, new Color(0.42f, 0.48f, 0.59f, bodyAlpha),
            angle, gearOrigin, gearScale);
        sprites.Draw(_gear, gearCenter + depth * 0.53f, null, new Color(0.63f, 0.68f, 0.75f, bodyAlpha),
            angle, gearOrigin, gearScale);
        sprites.Draw(_gear, gearCenter, null, Color.White.WithAlpha(bodyAlpha), angle, gearOrigin, gearScale);
        DrawGearLighting(sprites, gearCenter, owlTop.Y + 26f * cell, cell, angle, bodyAlpha);
        // Неподвижный горизонтальный срез: вращается шестерёнка, но видна только её верхняя половина.
        sprites.DrawRect(new Vector2(0f, gearCenter.Y), new Vector2(width, height - gearCenter.Y), background);
        sprites.Draw(_owl, owlTop, null, Color.White.WithAlpha(bodyAlpha), 0f, Vector2.Zero, new Vector2(cell));
        sprites.Draw(_eyes, owlTop, null, Color.White.WithAlpha(eyesAlpha), 0f, Vector2.Zero, new Vector2(cell));

        // Надписи запечены в двух нативных размерах, без растяжения мелкого атласа шрифта в 480p и 960p.
        float captionScale = fit / _captionDetail;
        var captionTop = new Vector2(MathF.Round(center.X - CaptionWidth * fit / 2f),
            MathF.Round(gearCenter.Y + 17f * fit));
        sprites.Draw(_caption, captionTop, null, Color.White.WithAlpha(captionAlpha), 0f, Vector2.Zero, new Vector2(captionScale));
    }

    // Отражение и тень стоят в координатах экрана и ложатся только на металл, а не в прорези.
    private static void DrawGearLighting(SpriteBatch sprites, Vector2 center, float feetY, float cell, float angle, float alpha)
    {
        if (alpha <= 0f || cell < 1f) return;
        float unit = MathF.Max(1f, MathF.Round(cell / 3f));
        float zoom = cell * 0.73f;
        float cos = MathF.Cos(angle);
        float sin = MathF.Sin(angle);
        var lit = new Color(0.77f, 0.88f, 0.98f, 0.25f * alpha);
        var reflected = new Color(0.84f, 0.63f, 0.35f, 0.23f * alpha);
        var shadow = new Color(0.028f, 0.046f, 0.082f, 0.57f * alpha);
        for (float dy = -MathF.Ceiling(20f * zoom / unit) * unit; dy < 0; dy += unit)
        {
            for (float dx = -MathF.Ceiling(20f * zoom / unit) * unit; dx < 20f * zoom; dx += unit)
            {
                float px = dx + unit / 2f;
                float py = dy + unit / 2f;
                float x = px / zoom;
                float y = py / zoom;
                float r = MathF.Sqrt(x * x + y * y);
                if (r < 12.2f || r > 20f) continue;
                float localAngle = MathF.Atan2(y * cos - x * sin, x * cos + y * sin);
                float edge = MathF.Cos(localAngle * 10f) > 0.10f ? 20f : 16.3f;
                if (r > edge - 0.27f) continue;

                float distanceToFoot = MathF.Abs(MathF.Abs(px) - 5.2f * cell);
                float belowFoot = center.Y + py - feetY;
                Color? shade = null;
                if (distanceToFoot < 2.6f * cell && belowFoot >= -0.10f * cell && belowFoot < 1.10f * cell)
                    shade = shadow;
                else if (distanceToFoot < 2.3f * cell && belowFoot >= 1.10f * cell && belowFoot < 1.72f * cell)
                    shade = reflected;
                else if (x + y < -16f && x < -0.9f && r - 14f is >= 0f and <= 1.15f)
                    shade = lit;

                if (shade is { } color)
                    sprites.DrawRect(center + new Vector2(dx, dy), new Vector2(unit), color);
            }
        }
    }

    private static uint FeatherLight(uint rgb, char pixel, int x, int y)
    {
        // Дискретные оттенки: ключевой свет слева сверху, правая боковина и низ чуть холоднее.
        return pixel switch
        {
            'K' when x + y < 22 => 0xd8e7f2u,
            'K' when x > 17 && y > 12 => 0xa2b9d1u,
            'K' when y > 20 => 0xb5c9ddu,
            'G' when x > 12 => 0x65819fu,
            'S' when y >= 25 && x < 12 => 0xb48c53u,
            'S' when y >= 25 => 0x826b4fu,
            _ => rgb,
        };
    }
    private static Texture LoadCaption(int detail)
    {
        string resource = $"Engine.Resources.PolarOwlCaption{detail}x.png";
        using Stream source = typeof(PolarOwlSplash).Assembly.GetManifestResourceStream(resource)
            ?? throw new InvalidOperationException($"Нет встроенного ресурса {resource}.");
        using var buffer = new MemoryStream();
        source.CopyTo(buffer);
        return Texture.LoadFromMemory(buffer.GetBuffer().AsSpan(0, (int)buffer.Length), pixelArt: false);
    }

    private static float Ease(float time, float start, float end)
    {
        float t = Math.Clamp((time - start) / (end - start), 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    private static Texture MakeOwl(bool eyesOnly)
    {
        var rgba = new byte[OwlWidth * OwlHeight * 4];
        for (int y = 0; y < OwlHeight; y++)
        for (int x = 0; x < OwlWidth; x++)
        {
            char pixel = Owl[y][x];
            bool eye = pixel is 'r' or 'R' or 'E' or 'P';
            if (eye != eyesOnly || pixel == '.') continue;
            uint rgb = pixel switch
            {
                'O' => 0x141f30u, 'K' => 0xc7d9ebu, 'G' => 0x7594b3u, 'H' => 0xfafafau,
                'F' => 0x59708fu, 'S' => 0x42546eu, 'r' => 0x85591fu, 'R' => 0xdc9633u,
                'E' => 0xffdb7au, 'P' => 0x291a0bu, _ => 0,
            };
            SetPixel(rgba, OwlWidth, x, y, eye ? rgb : FeatherLight(rgb, pixel, x, y));
        }
        return Texture.FromPixels(rgba, OwlWidth, OwlHeight, pixelArt: true);
    }

    private static Texture MakeGear()
    {
        const int size = GearSize * GearDetail;
        var rgba = new byte[size * size * 4];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float dx = (x + 0.5f) / GearDetail - GearSize / 2f;
            float dy = (y + 0.5f) / GearDetail - GearSize / 2f;
            float r = MathF.Sqrt(dx * dx + dy * dy);
            float angle = MathF.Atan2(dy, dx);
            float tooth = MathF.Cos(angle * 10f);
            float outer = tooth > 0.10f ? 20f : 16.3f;
            if (r > outer || r < 4.1f) continue;
            bool spoke = MathF.Cos(angle * 5f) > 0.63f;
            if (r > 7.6f && r < 12.2f && !spoke) continue;
            uint rgb = r > outer - 1.25f || r < 5f ? 0x283b53u
                : r >= 14f && r < 15.4f ? 0x8299afu
                : r >= 15.4f && r < 17.0f ? 0x4c6886u
                : r >= 17.0f ? 0x637b93u : 0x566d87u;
            // Метка на ободе делает вращение заметным, не затмевая глаза совы.
            if (dx > 12f && MathF.Abs(dy) < 1.2f && r is > 13f and < 17f) rgb = 0xb48b4eu;
            SetPixel(rgba, size, x, y, rgb);
        }
        return Texture.FromPixels(rgba, size, size, pixelArt: false);
    }

    private static void SetPixel(byte[] rgba, int width, int x, int y, uint rgb)
    {
        int i = (y * width + x) * 4;
        rgba[i] = (byte)(rgb >> 16);
        rgba[i + 1] = (byte)(rgb >> 8);
        rgba[i + 2] = (byte)rgb;
        rgba[i + 3] = 255;
    }

    public void Dispose()
    {
        _caption.Dispose();
        _gear.Dispose();
        _eyes.Dispose();
        _owl.Dispose();
    }

    // Форма и оперение соответствуют новой эмблеме редактора; глаза рисуются отдельным слоем.
    private static readonly string[] Owl =
    [
        "....OO............OO....",
        "...OKKO..........OKKO...",
        "...OKKKO........OKKKO...",
        "..OKKKKKOOOOOOOOKKKKKO..",
        "..OKKHKKKKKKKKKKKKHKKO..",
        ".OKKKKKKKKKKKKKKKKKKKKO.",
        ".OKKGGGGGKKKKKKGGGGGKKO.",
        "OKKGGrrrGGKKKKGGrrrGGKKO",
        "OKKGrERRrGKKKKGrERRrGKKO",
        "OKKGrRPRrGKSSKGrRPRrGKKO",
        "OKKGGrrrGGKSSKGGrrrGGKKO",
        "OKKKGGGGGKKKKKKGGGGGKKKO",
        "OKKHKKKKKKKKKKKKKKKKHKKO",
        "OKKKKKKKKFKKKKFKKKKKKKKO",
        "OKKKFKKFKKKFFKKKFKKFKKKO",
        "OKKFKKFKKFKKKKFKKFKKFKKO",
        "OKKKFKKFKKKFFKKKFKKFKKKO",
        "OKKFKKFKKFKKKKFKKFKKFKKO",
        "OKKKFKKFKKKFFKKKFKKFKKKO",
        "OKHKKFKKFKKKKKKFKKFKKHKO",
        "OKHKKKKKKKKKKKKKKKKKKHKO",
        ".OKHKKKKKKKKKKKKKKKKHKO.",
        ".OKKKKKKKKKKKKKKKKKKKKO.",
        "..OKKKKKKKKKKKKKKKKKKO..",
        "..OOKKKKKKKKKKKKKKKKOO..",
        "....OOOSSOOOOOOSSOOO....",
        "......S.S.S..S.S.S......",
        "........................",
    ];
}
