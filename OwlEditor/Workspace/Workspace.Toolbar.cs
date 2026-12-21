using Brutal.ImGuiApi;
using float2 = Brutal.Numerics.float2;
using float4 = Brutal.Numerics.float4;

namespace OwlEditor;

internal sealed partial class Workspace
{
    private enum ToolbarIcon { Play, Pause, Step, Stop }

    private readonly record struct ToolbarColors(float4 Surface, float4 Hover, float4 Press, float4 Rim, float4 Ink);

    // Своя палитра полосы: остальные окна редактора не меняются.
    private static readonly float4 ToolbarBackground = new(0.102f, 0.108f, 0.125f, 1f);
    private static readonly float4 ToolbarEdge = new(0.22f, 0.23f, 0.26f, 1f);
    private static readonly float4 ToolbarQuiet = new(0.69f, 0.71f, 0.76f, 1f);
    private static readonly float4 ToolbarAmber = new(0.98f, 0.72f, 0.36f, 1f);
    private static readonly float4 ToolbarTransparent = new(0f, 0f, 0f, 0f);
    private static readonly ToolbarColors ToolbarNeutral = new(
        new float4(0.157f, 0.166f, 0.187f, 1f), new float4(0.211f, 0.228f, 0.254f, 1f),
        new float4(0.26f, 0.28f, 0.31f, 1f), new float4(0.27f, 0.29f, 0.33f, 1f),
        new float4(0.86f, 0.88f, 0.91f, 1f));
    private static readonly ToolbarColors ToolbarDisabled = ToolbarNeutral with
    {
        Rim = new float4(0.23f, 0.24f, 0.27f, 1f), Ink = new float4(0.42f, 0.44f, 0.49f, 1f)
    };
    private static readonly ToolbarColors ToolbarPrimary = new(
        new float4(0.23f, 0.188f, 0.136f, 1f), new float4(0.32f, 0.248f, 0.163f, 1f),
        new float4(0.37f, 0.28f, 0.174f, 1f), new float4(0.45f, 0.33f, 0.20f, 1f), ToolbarAmber);
    private static readonly ToolbarColors ToolbarLive = ToolbarPrimary with
    {
        Surface = new float4(0.33f, 0.25f, 0.164f, 1f), Rim = new float4(0.60f, 0.43f, 0.25f, 1f)
    };
    private static readonly ToolbarColors ToolbarAlert = new(
        new float4(0.205f, 0.152f, 0.164f, 1f), new float4(0.294f, 0.184f, 0.192f, 1f),
        new float4(0.34f, 0.202f, 0.205f, 1f), new float4(0.39f, 0.246f, 0.258f, 1f),
        new float4(0.94f, 0.66f, 0.64f, 1f));

    private const float ToolbarRounding = 5f;
    private const float ToolbarTextInset = 22f;
    private const float ToolbarTextTail = 10f;

    private void DrawEditorToolbar()
    {
        bool playing = IsPlaying;
        bool paused = playing && IsPaused;
        bool dirty = IsDirty;
        bool scriptsBuilding = _scripts.IsBuilding;
        bool scriptsFailed = _scripts.HasErrors;
        bool gameBuilding = _builder.IsBusy;
        int errors = EditorLog.ErrorCount;

        string mode = paused ? "Режим: Пауза" : playing ? "Режим: Игра" : "Режим: Правка";
        string play = paused ? "Продолжить" : "Играть";
        string save = dirty ? "Не сохранено" : ScenePath is null ? "Сцена без имени" : "Сцена сохранена";
        string compile = scriptsBuilding ? "Компиляция…" : scriptsFailed ? "Скрипты: ошибки"
            : _scripts.Assembly is not null ? "Скрипты: готовы" : "Скрипты: ожидание";
        string build = gameBuilding ? "Сборка игры…" : "Сборка: нет";
        string error = errors > 0 ? $"Ошибок: {errors}" : scriptsFailed ? "Ошибки скриптов" : "Ошибок: нет";
        bool hasErrors = scriptsFailed || errors > 0;

        var viewport = ImGui.GetMainViewport();
        var padding = new float2(12f, 5f);
        var spacing = new float2(7f, 5f);
        float rowHeight = MathF.Max(30f, ImGui.GetFrameHeight() + 4f);
        float buttonWidth = rowHeight + 5f;
        float available = MathF.Max(1f, viewport.WorkSize.X - padding.X * 2f - 2f);
        float Width(string label) => MathF.Ceiling(ImGui.CalcTextSize(label).X) + ToolbarTextInset + ToolbarTextTail;
        float modeWidth = MathF.Max(Width("Режим: Правка"), MathF.Max(Width("Режим: Пауза"), Width("Режим: Игра")));
        Span<float> controls = stackalloc float[] { modeWidth, buttonWidth, buttonWidth, buttonWidth, buttonWidth };
        // Статусы меняются независимо, но их ширина не должна сдвигать кнопки или доки.
        Span<float> statuses = stackalloc float[]
        {
            MathF.Max(Width("Сцена сохранена"), MathF.Max(Width("Сцена без имени"), Width("Не сохранено"))),
            MathF.Max(Width("Скрипты: ожидание"), MathF.Max(Width("Скрипты: ошибки"),
                MathF.Max(Width("Скрипты: готовы"), Width("Компиляция…")))),
            MathF.Max(Width("Сборка: нет"), Width("Сборка игры…")),
            MathF.Max(Width("Ошибки скриптов"), MathF.Max(Width("Ошибок: нет"), Width(error)))
        };
        float controlsWidth = ToolbarWidth(controls, spacing.X);
        float statusWidth = ToolbarWidth(statuses, spacing.X);
        bool oneRow = controlsWidth + statusWidth + spacing.X * 2f <= available;
        int rows = oneRow ? 1 : ToolbarRows(controls, available, spacing.X) + ToolbarRows(statuses, available, spacing.X);
        float height = padding.Y * 2f + rowHeight * rows + spacing.Y * (rows - 1);

        // Боковая полоса резервирует место для доков так же, как главное меню.
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, in padding);
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, in spacing);
        ImGui.PushStyleVar(ImGuiStyleVar.FrameRounding, ToolbarRounding);
        ImGui.PushStyleVar(ImGuiStyleVar.FrameBorderSize, 1f);
        ImGui.PushStyleColor(ImGuiCol.WindowBg, in ToolbarBackground);
        bool visible = ImGui.Internal.BeginViewportSideBar("##NightOwlToolbar"u8, viewport, ImGuiDir.Up, height,
            ImGuiWindowFlags.NoDocking | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoScrollbar |
            ImGuiWindowFlags.NoScrollWithMouse | ImGuiWindowFlags.NoFocusOnAppearing);
        try
        {
            if (!visible)
                return;

            var origin = ImGui.GetWindowPos();
            var size = ImGui.GetWindowSize();
            var edgeStart = new float2(origin.X, origin.Y + size.Y - 1f);
            var edgeEnd = new float2(origin.X + size.X, edgeStart.Y);
            ImGui.GetWindowDrawList().AddLine(in edgeStart, in edgeEnd, Gui.Rgba(ToolbarEdge), 1f);

            float statusX = ImGui.GetCursorPosX() + ImGui.GetContentRegionAvail().X - statusWidth;
            float used = 0;
            PlaceToolbarItem(modeWidth, available, spacing.X, ref used, true);
            ToolbarBadge(mode, playing ? ToolbarAmber : ToolbarQuiet, playing, modeWidth, rowHeight,
                "Текущий режим редактора");
            PlaceToolbarItem(buttonWidth, available, spacing.X, ref used, true);
            if (ToolbarButton(play, ToolbarIcon.Play, buttonWidth, rowHeight, !playing || paused, playing && !paused,
                paused ? "Продолжить игру · Ctrl+Shift+P" : playing ? "Игра запущена" : "Запустить игру · Ctrl+P"))
                Defer(Play);
            PlaceToolbarItem(buttonWidth, available, spacing.X, ref used, true);
            if (ToolbarButton("Пауза", ToolbarIcon.Pause, buttonWidth, rowHeight, playing, paused,
                paused ? "Снять паузу · Ctrl+Shift+P" : "Поставить игру на паузу · Ctrl+Shift+P"))
                Defer(TogglePause);
            PlaceToolbarItem(buttonWidth, available, spacing.X, ref used, true);
            if (ToolbarButton("Шаг", ToolbarIcon.Step, buttonWidth, rowHeight, playing, false,
                paused ? "Выполнить один кадр; игра останется на паузе" : "Поставить игру на паузу и выполнить один кадр"))
                Defer(Step);
            PlaceToolbarItem(buttonWidth, available, spacing.X, ref used, true);
            if (ToolbarButton("Стоп", ToolbarIcon.Stop, buttonWidth, rowHeight, playing, false,
                "Остановить игру и вернуть сцену как была · Ctrl+P"))
                Defer(Stop);

            if (oneRow)
            {
                ImGui.SameLine(0, spacing.X * 2f);
                ImGui.SetCursorPosX(MathF.Max(ImGui.GetCursorPosX(), statusX));
            }
            used = 0;
            PlaceToolbarItem(statuses[0], available, spacing.X, ref used, true);
            ToolbarBadge(save, dirty ? ToolbarAmber : ToolbarQuiet, dirty, statuses[0], rowHeight,
                "Сохранить редактируемую сцену · Ctrl+S");
            PlaceToolbarItem(statuses[1], available, spacing.X, ref used, true);
            ToolbarBadge(compile, scriptsBuilding ? ToolbarAmber : scriptsFailed ? ToolbarAlert.Ink : ToolbarQuiet,
                scriptsBuilding || scriptsFailed, statuses[1], rowHeight, "Пересобрать скрипты · Ctrl+R");
            PlaceToolbarItem(statuses[2], available, spacing.X, ref used, true);
            ToolbarBadge(build, gameBuilding ? ToolbarAmber : ToolbarQuiet, gameBuilding, statuses[2], rowHeight,
                "Сборка игры · Ctrl+B");
            PlaceToolbarItem(statuses[3], available, spacing.X, ref used, true);
            var errorTop = ImGui.GetCursorScreenPos();
            if (ToolbarHitTarget(error + "###OwlToolbarErrors", statuses[3], rowHeight, true,
                hasErrors ? ToolbarAlert : ToolbarNeutral))
                ImGui.SetWindowFocus("Консоль"u8);
            DrawToolbarCaption(error, errorTop, rowHeight, hasErrors ? ToolbarAlert.Ink : ToolbarQuiet, hasErrors);
            ToolbarTooltip("Открыть консоль: ошибки и журнал сборки");
        }
        finally
        {
            ImGui.End();
            ImGui.PopStyleColor(1);
            ImGui.PopStyleVar(4);
        }
    }

    private static bool ToolbarButton(string label, ToolbarIcon icon, float width, float height, bool enabled,
        bool selected, string tooltip)
    {
        var top = ImGui.GetCursorScreenPos();
        var colors = selected ? ToolbarLive : !enabled ? ToolbarDisabled
            : icon == ToolbarIcon.Play ? ToolbarPrimary : icon == ToolbarIcon.Stop ? ToolbarAlert : ToolbarNeutral;
        bool clicked = ToolbarHitTarget(label, width, height, enabled, colors);
        DrawToolbarIcon(icon, top, width, height, Gui.Rgba(colors.Ink));
        ToolbarTooltip(tooltip);
        return clicked;
    }

    private static bool ToolbarHitTarget(string label, float width, float height, bool enabled, ToolbarColors colors)
    {
        float2? size = new float2(width, height);
        var (surface, hover, press, rim, _) = colors;
        ImGui.PushStyleColor(ImGuiCol.Button, in surface);
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, in hover);
        ImGui.PushStyleColor(ImGuiCol.ButtonActive, in press);
        ImGui.PushStyleColor(ImGuiCol.Border, in rim);
        // Старые подписи оставляем в ID кнопок, видимый текст рисуем сами.
        ImGui.PushStyleColor(ImGuiCol.Text, in ToolbarTransparent);
        ImGui.BeginDisabled(!enabled);
        bool clicked = ImGui.Button(label, in size);
        ImGui.EndDisabled();
        ImGui.PopStyleColor(5);
        return clicked;
    }

    private static void DrawToolbarIcon(ToolbarIcon icon, float2 top, float width, float height, ImColor8 color)
    {
        var draw = ImGui.GetWindowDrawList();
        float x = MathF.Floor(top.X + width * 0.5f);
        float y = MathF.Floor(top.Y + height * 0.5f);
        float scale = height / 30f;

        float2 At(float dx, float dy) => new(x + dx * scale, y + dy * scale);

        void Triangle(float left, float right)
        {
            var a = At(left, -5.5f);
            var b = At(right, 0f);
            var c = At(left, 5.5f);
            draw.AddTriangleFilled(in a, in b, in c, color);
        }

        void Box(float left, float topEdge, float right, float bottom, float rounding)
        {
            var a = At(left, topEdge);
            var b = At(right, bottom);
            draw.AddRectFilled(in a, in b, color, rounding * scale);
        }

        switch (icon)
        {
            case ToolbarIcon.Play:
                Triangle(-4.5f, 6f);
                break;
            case ToolbarIcon.Pause:
                Box(-5f, -5.5f, -1.5f, 5.5f, 0.7f);
                Box(1.5f, -5.5f, 5f, 5.5f, 0.7f);
                break;
            case ToolbarIcon.Step:
                Triangle(-6.5f, 1.5f);
                Box(3.2f, -5.5f, 5.8f, 5.5f, 0.6f);
                break;
            case ToolbarIcon.Stop:
                Box(-4.8f, -4.8f, 4.8f, 4.8f, 1.1f);
                break;
        }
    }

    private static void ToolbarTooltip(string text)
    {
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.DelayShort | ImGuiHoveredFlags.AllowWhenDisabled))
            ImGui.SetTooltip(text);
    }

    private static void ToolbarBadge(string label, float4 color, bool signal, float width, float height, string tooltip)
    {
        var top = ImGui.GetCursorScreenPos();
        var bottom = new float2(top.X + width, top.Y + height);
        var draw = ImGui.GetWindowDrawList();
        draw.AddRectFilled(in top, in bottom, Gui.Rgba(color, signal ? 0.10f : 0.045f), ToolbarRounding);
        draw.AddRect(in top, in bottom, Gui.Rgba(signal ? color : ToolbarEdge, signal ? 0.31f : 1f),
            ToolbarRounding, ImDrawFlags.None, 1f);
        DrawToolbarCaption(label, top, height, color, signal);
        var size = new float2(width, height);
        ImGui.Dummy(in size);
        ToolbarTooltip(tooltip);
    }

    private static void DrawToolbarCaption(string label, float2 top, float height, float4 color, bool signal)
    {
        var draw = ImGui.GetWindowDrawList();
        var marker = new float2(top.X + 11f, top.Y + height * 0.5f);
        float textHeight = ImGui.CalcTextSize(label).Y;
        var text = new float2(top.X + ToolbarTextInset, MathF.Floor(top.Y + (height - textHeight) * 0.5f));
        draw.AddCircleFilled(in marker, 2.5f, Gui.Rgba(color, signal ? 1f : 0.58f), 12);
        draw.AddText(in text, Gui.Rgba(color), label);
    }

    private static float ToolbarWidth(ReadOnlySpan<float> widths, float gap)
    {
        float total = (widths.Length - 1) * gap;
        foreach (float width in widths)
            total += width;
        return total;
    }

    private static int ToolbarRows(ReadOnlySpan<float> widths, float available, float gap)
    {
        float used = 0;
        int rows = 0;
        foreach (float width in widths)
            if (PlaceToolbarItem(width, available, gap, ref used, false))
                rows++;
        return rows;
    }

    // Один расчёт переноса для резервирования места и для отрисовки.
    private static bool PlaceToolbarItem(float width, float available, float gap, ref float used, bool draw)
    {
        bool newRow = used == 0 || used + gap + width > available;
        if (!newRow && draw)
            ImGui.SameLine(0, gap);
        used = newRow ? width : used + gap + width;
        return newRow;
    }
}
