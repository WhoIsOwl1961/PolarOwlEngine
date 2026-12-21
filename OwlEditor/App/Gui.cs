using System.Numerics;
using Brutal.ImGuiApi;
using Engine.Graphics;
using float2 = Brutal.Numerics.float2;
using float4 = Brutal.Numerics.float4;

namespace OwlEditor;

/// <summary>Мелкие помощники для окон на Dear ImGui.</summary>
internal static class Gui
{
    public static readonly float4 Accent = new(0.98f, 0.66f, 0.25f, 1f);
    public static float4 TextColor => IsLightTheme ? new(.15f,.20f,.27f,1f) : new(.92f,.92f,.94f,1f);
    public static float4 AccentText => IsLightTheme ? new(.50f,.28f,.08f,1f) : Accent;
    public static float4 Muted => IsLightTheme ? new(.33f,.39f,.48f,1f) : new(.6f,.62f,.68f,1f);
    public static float4 ErrorColor => IsLightTheme ? new(.68f,.13f,.15f,1f) : new(1f,.42f,.4f,1f);
    public static float4 WarningColor => IsLightTheme ? new(.52f,.30f,.05f,1f) : new(1f,.8f,.35f,1f);
    public static float4 GoodColor => IsLightTheme ? new(.15f,.44f,.24f,1f) : new(.45f,.85f,.5f,1f);

    /// <summary>Цвет для рисования (ImDrawList).</summary>
    public static ImColor8 Rgba(float r, float g, float b, float a = 1f) =>
        new((byte)(Math.Clamp(r, 0f, 1f) * 255f), (byte)(Math.Clamp(g, 0f, 1f) * 255f), (byte)(Math.Clamp(b, 0f, 1f) * 255f), (byte)(Math.Clamp(a, 0f, 1f) * 255f));

    public static ImColor8 Rgba(float4 c, float alpha = 1f) => Rgba(c.X, c.Y, c.Z, c.W * alpha);

    /// <summary>
    /// Тёмная тема редактора с тёплым оранжевым акцентом (цвет совы One Owl Step).
    /// </summary>
    internal static bool IsLightTheme { get; private set; }
    private static long _nextSystemThemePoll;

    internal static bool ReadSystemLightTheme()
    {
        if (!OperatingSystem.IsWindows()) return false;
        try
        {
            return Microsoft.Win32.Registry.GetValue(
                @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                "AppsUseLightTheme", 0) is 1;
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or IOException or System.Security.SecurityException)
        {
            return false;
        }
    }

    internal static void RefreshSystemTheme(EditorTheme theme)
    {
        long now = Environment.TickCount64;
        if (theme != EditorTheme.System || now < _nextSystemThemePoll) return;
        _nextSystemThemePoll = now + 1_000;
        bool light = ReadSystemLightTheme();
        if (IsLightTheme != light) ApplyPalette(light);
    }

    public static void ApplyTheme(EditorTheme theme = EditorTheme.Dark)
    {
        _nextSystemThemePoll = Environment.TickCount64 + 1_000;
        ApplyPalette(theme == EditorTheme.Light || theme == EditorTheme.System && ReadSystemLightTheme());
    }

    private static void ApplyPalette(bool light)
    {
        IsLightTheme = light;
        var style = ImGui.GetStyle();
        if (light) ImGui.StyleColorsLight(style);
        else ImGui.StyleColorsDark(style);
        style.WindowRounding = 6f;
        style.ChildRounding = 6f;
        style.FrameRounding = 5f;
        style.PopupRounding = 6f;
        style.GrabRounding = 4f;
        style.TabRounding = 5f;
        style.ScrollbarRounding = 6f;
        style.WindowBorderSize = 1f;
        style.FrameBorderSize = 0f;
        style.FramePadding = new float2(9f, 5f);
        style.ItemSpacing = new float2(8f, 6f);
        style.WindowPadding = new float2(10f, 10f);
        style.ScrollbarSize = 12f;

        var colors = System.Runtime.InteropServices.MemoryMarshal.CreateSpan(ref style.Colors.Items, (int)ImGuiCol.COUNT);
        Set(colors, ImGuiCol.Text, 0.92f, 0.92f, 0.94f);
        Set(colors, ImGuiCol.TextDisabled, 0.48f, 0.49f, 0.54f);
        Set(colors, ImGuiCol.WindowBg, 0.105f, 0.11f, 0.13f);
        Set(colors, ImGuiCol.ChildBg, 0f, 0f, 0f, 0f);
        Set(colors, ImGuiCol.PopupBg, 0.12f, 0.125f, 0.15f, 0.98f);
        Set(colors, ImGuiCol.Border, 0.2f, 0.21f, 0.25f);
        Set(colors, ImGuiCol.FrameBg, 0.16f, 0.165f, 0.195f);
        Set(colors, ImGuiCol.FrameBgHovered, 0.2f, 0.205f, 0.24f);
        Set(colors, ImGuiCol.FrameBgActive, 0.24f, 0.245f, 0.29f);
        Set(colors, ImGuiCol.TitleBg, 0.085f, 0.09f, 0.105f);
        Set(colors, ImGuiCol.TitleBgActive, 0.1f, 0.105f, 0.125f);
        Set(colors, ImGuiCol.MenuBarBg, 0.085f, 0.09f, 0.105f);
        Set(colors, ImGuiCol.ScrollbarBg, 0f, 0f, 0f, 0f);
        Set(colors, ImGuiCol.ScrollbarGrab, 0.25f, 0.26f, 0.3f);
        Set(colors, ImGuiCol.CheckMark, 0.98f, 0.66f, 0.25f);
        Set(colors, ImGuiCol.SliderGrab, 0.98f, 0.66f, 0.25f);
        Set(colors, ImGuiCol.SliderGrabActive, 1f, 0.75f, 0.35f);
        Set(colors, ImGuiCol.Button, 0.19f, 0.195f, 0.23f);
        Set(colors, ImGuiCol.ButtonHovered, 0.25f, 0.255f, 0.3f);
        Set(colors, ImGuiCol.ButtonActive, 0.3f, 0.305f, 0.36f);
        Set(colors, ImGuiCol.Header, 0.98f, 0.66f, 0.25f, 0.22f);
        Set(colors, ImGuiCol.HeaderHovered, 0.98f, 0.66f, 0.25f, 0.32f);
        Set(colors, ImGuiCol.HeaderActive, 0.98f, 0.66f, 0.25f, 0.45f);
        Set(colors, ImGuiCol.Separator, 0.2f, 0.21f, 0.25f);
        Set(colors, ImGuiCol.SeparatorHovered, 0.98f, 0.66f, 0.25f, 0.6f);
        Set(colors, ImGuiCol.SeparatorActive, 0.98f, 0.66f, 0.25f);
        Set(colors, ImGuiCol.ResizeGrip, 0.98f, 0.66f, 0.25f, 0.15f);
        Set(colors, ImGuiCol.ResizeGripHovered, 0.98f, 0.66f, 0.25f, 0.5f);
        Set(colors, ImGuiCol.ResizeGripActive, 0.98f, 0.66f, 0.25f, 0.8f);
        Set(colors, ImGuiCol.Tab, 0.13f, 0.135f, 0.16f);
        Set(colors, ImGuiCol.TabHovered, 0.25f, 0.255f, 0.3f);
        Set(colors, ImGuiCol.TabSelected, 0.19f, 0.195f, 0.23f);
        Set(colors, ImGuiCol.TabSelectedOverline, 0.98f, 0.66f, 0.25f);
        Set(colors, ImGuiCol.TabDimmed, 0.11f, 0.115f, 0.135f);
        Set(colors, ImGuiCol.TabDimmedSelected, 0.16f, 0.165f, 0.195f);
        Set(colors, ImGuiCol.DockingPreview, 0.98f, 0.66f, 0.25f, 0.5f);
        Set(colors, ImGuiCol.TextSelectedBg, 0.98f, 0.66f, 0.25f, 0.35f);
        Set(colors, ImGuiCol.DragDropTarget, 0.98f, 0.66f, 0.25f);
        Set(colors, ImGuiCol.NavCursor, 0.98f, 0.66f, 0.25f);
        Set(colors, ImGuiCol.TableHeaderBg, 0.14f, 0.145f, 0.17f);
        Set(colors, ImGuiCol.TableRowBgAlt, 1f, 1f, 1f, 0.025f);
        Set(colors, ImGuiCol.ModalWindowDimBg, 0.02f, 0.02f, 0.03f, 0.6f);

        if (!light) return;
        Set(colors, ImGuiCol.Text, .15f, .20f, .27f);
        Set(colors, ImGuiCol.TextDisabled, .41f, .46f, .54f);
        Set(colors, ImGuiCol.WindowBg, .95f, .97f, .99f);
        Set(colors, ImGuiCol.PopupBg, .98f, .99f, 1f, .99f);
        Set(colors, ImGuiCol.Border, .72f, .78f, .85f);
        Set(colors, ImGuiCol.FrameBg, .89f, .93f, .97f);
        Set(colors, ImGuiCol.FrameBgHovered, .82f, .88f, .94f);
        Set(colors, ImGuiCol.FrameBgActive, .76f, .84f, .91f);
        Set(colors, ImGuiCol.TitleBg, .87f, .91f, .96f);
        Set(colors, ImGuiCol.TitleBgActive, .83f, .89f, .95f);
        Set(colors, ImGuiCol.MenuBarBg, .90f, .94f, .98f);
        Set(colors, ImGuiCol.ScrollbarGrab, .65f, .73f, .82f);
        Set(colors, ImGuiCol.Button, .86f, .91f, .96f);
        Set(colors, ImGuiCol.ButtonHovered, .80f, .87f, .94f);
        Set(colors, ImGuiCol.ButtonActive, .75f, .84f, .91f);
        Set(colors, ImGuiCol.Separator, .72f, .78f, .85f);
        Set(colors, ImGuiCol.Tab, .87f, .91f, .95f);
        Set(colors, ImGuiCol.TabHovered, .80f, .87f, .94f);
        Set(colors, ImGuiCol.TabSelected, .96f, .97f, .99f);
        Set(colors, ImGuiCol.TabDimmed, .88f, .91f, .95f);
        Set(colors, ImGuiCol.TabDimmedSelected, .92f, .95f, .98f);
        Set(colors, ImGuiCol.TableHeaderBg, .89f, .93f, .97f);
        Set(colors, ImGuiCol.TableRowBgAlt, .19f, .29f, .39f, .045f);
    }

    private static void Set(Span<float4> colors, ImGuiCol id, float r, float g, float b, float a = 1f) =>
        colors[(int)id] = new float4(r, g, b, a);

    // Полярная сова 24×28: светлое оперение и охристые глаза.
    // O — контур, K — перья, G — тень, H — блик, F — узор на груди,
    // r — тёмный ободок глаза, R — глаз, E — блик в глазу, P — зрачок, S — клюв и когти.
    private static readonly string[] PixelOwl =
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

    // Пиксельный шрифт 5×7 для надписи «POLAR OWL ENGINE».
    private static readonly Dictionary<char, string[]> PixelFont = new()
    {
        ['O'] = [".###.", "#...#", "#...#", "#...#", "#...#", "#...#", ".###."],
        ['P'] = ["####.", "#...#", "#...#", "####.", "#....", "#....", "#...."],
        ['A'] = [".###.", "#...#", "#...#", "#####", "#...#", "#...#", "#...#"],
        ['R'] = ["####.", "#...#", "#...#", "####.", "#.#..", "#..#.", "#...#"],
        ['W'] = ["#...#", "#...#", "#...#", "#.#.#", "#.#.#", "##.##", "#...#"],
        ['L'] = ["#....", "#....", "#....", "#....", "#....", "#....", "#####"],
        ['E'] = ["#####", "#....", "#....", "####.", "#....", "#....", "#####"],
        ['N'] = ["#...#", "##..#", "#.#.#", "#.#.#", "#..##", "#...#", "#...#"],
        ['G'] = [".###.", "#...#", "#....", "#.###", "#...#", "#...#", ".###."],
        ['I'] = ["###", ".#.", ".#.", ".#.", ".#.", ".#.", "###"],
        ['H'] = ["#...#", "#...#", "#...#", "#####", "#...#", "#...#", "#...#"],
        ['T'] = ["#####", "..#..", "..#..", "..#..", "..#..", "..#..", "..#.."],
    };

    /// <summary>Ширина пиксельной совы в клетках.</summary>
    public const int OwlCells = 24;

    /// <summary>Высота пиксельной совы в клетках.</summary>
    public const int OwlRows = 28;

    /// <summary>
    /// Пиксельная сова: квадратики pixel×pixel, левый верхний угол — topLeft.
    /// Глаза светятся и «дышат», раз в несколько секунд сова моргает.
    /// </summary>
    public static void DrawPixelOwl(ImDrawListPtr draw, float2 topLeft, float pixel, float time)
    {
        bool blink = time % 4.6f > 4.42f;
        float pulse = 0.5f + 0.5f * MathF.Sin(time * 2.2f);

        // Мягкое охристое свечение за глазами.
        for (int eye = 0; eye < 2; eye++)
        {
            var center = new float2(topLeft.X + (eye == 0 ? 6.5f : 17.5f) * pixel, topLeft.Y + 9f * pixel);
            if (blink)
                break;
            for (int i = 3; i >= 1; i--)
                draw.AddCircleFilled(in center, pixel * (2.2f + i * 0.9f + pulse * 0.4f), Rgba(0.95f, 0.62f, 0.19f, 0.027f + 0.027f * pulse), 32);
        }
        // Тень под совой.
        var shadowMin = new float2(topLeft.X + pixel * 3f, topLeft.Y + pixel * 27f);
        var shadowMax = new float2(topLeft.X + pixel * 21f, topLeft.Y + pixel * 28f);
        draw.AddRectFilled(in shadowMin, in shadowMax, Rgba(0f, 0f, 0f, 0.45f));

        for (int y = 0; y < PixelOwl.Length; y++)
        {
            string row = PixelOwl[y];
            for (int x = 0; x < row.Length; x++)
            {
                char c = row[x];
                if (blink && y is >= 7 and <= 10 && c is 'R' or 'E' or 'P')
                    c = y == 9 ? 'r' : 'G'; // веки закрыты — тёмная охристая щёлка
                ImColor8? color = c switch
                {
                    'O' => Rgba(0.08f, 0.12f, 0.19f),
                    'K' => Rgba(0.78f, 0.85f, 0.92f),
                    'G' => Rgba(0.46f, 0.58f, 0.7f),
                    'H' => Rgba(0.98f, 0.98f, 0.98f),
                    'F' => Rgba(0.35f, 0.44f, 0.56f),
                    'r' => Rgba(0.52f, 0.35f, 0.12f),
                    'R' => Rgba(0.80f + 0.12f * pulse, 0.55f + 0.08f * pulse, 0.20f),
                    'E' => Rgba(1f, 0.86f, 0.48f),
                    'P' => Rgba(0.16f, 0.10f, 0.045f),
                    'S' => Rgba(0.26f, 0.33f, 0.43f),
                    _ => null,
                };
                if (color is not { } fill)
                    continue;
                var min = new float2(MathF.Floor(topLeft.X + x * pixel), MathF.Floor(topLeft.Y + y * pixel));
                var max = new float2(MathF.Floor(topLeft.X + (x + 1) * pixel), MathF.Floor(topLeft.Y + (y + 1) * pixel));
                draw.AddRectFilled(in min, in max, fill);
            }
        }
    }

    /// <summary>Надпись пиксельным шрифтом (буквы N I G H T O W L E и пробел), с тенью на пиксель.</summary>
    public static void DrawPixelText(ImDrawListPtr draw, float2 position, float pixel, string text, ImColor8 color, bool drawShadow = true)
    {
        var shadow = Rgba(0f, 0f, 0f, 0.55f);
        if (drawShadow) DrawPixelGlyphs(draw, new float2(position.X + pixel, position.Y + pixel), pixel, text, shadow);
        DrawPixelGlyphs(draw, position, pixel, text, color);
    }

    /// <summary>Ширина надписи пиксельным шрифтом.</summary>
    public static float PixelTextWidth(string text, float pixel)
    {
        float width = 0f;
        foreach (char c in text)
            width += (PixelFont.TryGetValue(c, out var glyph) ? glyph[0].Length : 3) * pixel + pixel;
        return MathF.Max(0f, width - pixel);
    }

    private static void DrawPixelGlyphs(ImDrawListPtr draw, float2 position, float pixel, string text, ImColor8 color)
    {
        float x = position.X;
        foreach (char c in text)
        {
            if (!PixelFont.TryGetValue(c, out var glyph))
            {
                x += 4f * pixel; // пробел
                continue;
            }
            for (int row = 0; row < glyph.Length; row++)
            {
                for (int column = 0; column < glyph[row].Length; column++)
                {
                    if (glyph[row][column] != '#')
                        continue;
                    var min = new float2(MathF.Floor(x + column * pixel), MathF.Floor(position.Y + row * pixel));
                    var max = new float2(MathF.Floor(x + (column + 1) * pixel), MathF.Floor(position.Y + (row + 1) * pixel));
                    draw.AddRectFilled(in min, in max, color);
                }
            }
            x += (glyph[0].Length + 1) * pixel;
        }
    }

    /// <summary>Текстура OpenGL для ImGui.Image.</summary>
    public static ImTextureRef Texture(uint glTexture) => new() { _TexID = new ImTextureID((nint)glTexture) };

    public static float2 F2(float x, float y) => new(x, y);

    public static float2 F2(Vector2 v) => new(v.X, v.Y);

    public static Vector2 V2(float2 v) => new(v.X, v.Y);

    public static float4 F4(Color c) => new(c.R, c.G, c.B, c.A);

    public static Color ToColor(float4 v) => new(v.X, v.Y, v.Z, v.W);

    /// <summary>Цветной текст.</summary>
    public static void Colored(float4 color, string text)
    {
        var c = color;
        ImGui.TextColored(in c, text);
    }

    /// <summary>Подсказка при наведении на последний элемент.</summary>
    public static void Tooltip(string text)
    {
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.DelayShort))
            ImGui.SetTooltip(text);
    }

    /// <summary>Кнопка заданной ширины (высота — обычная).</summary>
    public static bool Button(string label, float width)
    {
        float2? size = new float2(width, 0f);
        return ImGui.Button(label, in size);
    }

    /// <summary>Кнопка заданного размера.</summary>
    public static bool Button(string label, float width, float height)
    {
        float2? size = new float2(width, height);
        return ImGui.Button(label, in size);
    }

    /// <summary>Кнопка с подсветкой (основное действие).</summary>
    public static bool AccentButton(string label, float width = 0f, float height = 0f)
    {
        var normal = new float4(0.85f, 0.52f, 0.16f, 1f);
        var hovered = new float4(0.95f, 0.62f, 0.24f, 1f);
        var active = new float4(0.75f, 0.45f, 0.12f, 1f);
        ImGui.PushStyleColor(ImGuiCol.Button, in normal);
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, in hovered);
        ImGui.PushStyleColor(ImGuiCol.ButtonActive, in active);
        bool pressed = Button(label, width, height);
        ImGui.PopStyleColor(3);
        return pressed;
    }

    /// <summary>Картинка-превью текстуры, вписанная в квадрат size×size.</summary>
    public static void Thumbnail(Texture texture, float size)
    {
        float scale = MathF.Min(size / texture.Width, size / texture.Height);
        var imageSize = new float2(MathF.Max(1f, texture.Width * scale), MathF.Max(1f, texture.Height * scale));
        float2? uv0 = null;
        float2? uv1 = null;
        ImGui.Image(Texture(texture.GlId), in imageSize, in uv0, in uv1);
    }

    /// <summary>Отступ по вертикали.</summary>
    public static void VSpace(float height)
    {
        var size = new float2(1f, height);
        ImGui.Dummy(in size);
    }

    /// <summary>Текст крупнее обычного (шрифт тот же, размер другой).</summary>
    public static void Title(string text, float size)
    {
        ImGui.PushFont(default, size);
        ImGui.Text(text);
        ImGui.PopFont();
    }
}
