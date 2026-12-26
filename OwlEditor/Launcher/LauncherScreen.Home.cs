using System.Globalization;
using System.Security;
using Brutal.ImGuiApi;
using float2 = Brutal.Numerics.float2;
using float4 = Brutal.Numerics.float4;

namespace OwlEditor;

internal sealed partial class LauncherScreen
{
    private static float4 CardFill => Gui.IsLightTheme ? new(.982f,.989f,1f,1f) : new(.108f,.117f,.139f,1f);
    private static float4 CardHover => Gui.IsLightTheme ? new(.90f,.944f,.986f,1f) : new(.148f,.157f,.179f,1f);
    private static float4 Stroke => Gui.IsLightTheme ? new(.73f,.79f,.86f,1f) : new(.205f,.219f,.252f,1f);
    private static float4 Light => Gui.TextColor;
    private static float4 AmberText => Gui.IsLightTheme ? Gui.AccentText : Amber;
    private static readonly float4 Amber = new(.989f, .709f, .338f, 1f);
    private static readonly float4 AmberInk = new(.16f, .10f, .055f, 1f);

    private const string YouTubeChannelUrl = "https://www.youtube.com/@OneOwlStepstudio";

    private sealed record RecentRow(RecentProject Project, string Name, bool Exists);
    private readonly List<RecentRow> _recentRows = new();
    private double _nextRecentCheck;

    private void DrawHome()
    {
        RefreshRecent();
        var latest = _recentRows.FirstOrDefault(row => row.Exists);
        float width = MathF.Max(1f, ImGui.GetContentRegionAvail().X);
        Gui.Colored(AmberText, "РАБОЧАЯ ОБЛАСТЬ");
        Gui.Title("Выбор проекта", width >= 600f ? 34f : 28f);
        Wrapped("Продолжи работу или начни новый проект.", Gui.Muted, width);
        Gui.VSpace(12f);
        if (Directory.Exists(EditorSettings.LegacyFolder) && Gui.Button("Проекты NightOwl…", 210f))
        {
            string? existing = NativeDialogs.PickFolder("Выбери проект", EditorSettings.LegacyFolder, 0);
            if (existing != null) QueueProject(existing);
        }
        if (_error is not null)
        {
            if (BeginCard("##launcher-error", width))
                Wrapped(_error, Gui.ErrorColor, ImGui.GetContentRegionAvail().X);
            ImGui.EndChild();
            Gui.VSpace(8f);
        }

        // В широкой рабочей области действия, история и помощь рядом; в узкой всё читается сверху вниз.
        if (width >= 910f)
        {
            DrawHomeColumns(width, latest, true);
        }
        else
        {
            DrawActions(width, latest, width >= 550f);
            Gui.VSpace(6f);
            if (width >= 550f)
                DrawHomeColumns(width, latest, false);
            else
            {
                DrawRecent(width);
                Gui.VSpace(12f);
                DrawHelp(width);
            }
        }
    }

    private void DrawHomeColumns(float width, RecentRow? latest, bool withActions)
    {
        var spacing = new float2(9f, 0f);
        ImGui.PushStyleVar(ImGuiStyleVar.CellPadding, in spacing);
        float2? size = new float2(width, 0f);
        const ImGuiTableFlags flags = ImGuiTableFlags.SizingStretchProp | ImGuiTableFlags.NoPadOuterX | ImGuiTableFlags.NoSavedSettings;
        if (ImGui.BeginTable("##launcher-columns"u8, withActions ? 3 : 2, flags, in size))
        {
            if (withActions)
                ImGui.TableSetupColumn("Действия"u8, ImGuiTableColumnFlags.WidthFixed, 235f);
            ImGui.TableSetupColumn("Проекты"u8, ImGuiTableColumnFlags.WidthStretch, 1f);
            ImGui.TableSetupColumn("Справка"u8, ImGuiTableColumnFlags.WidthFixed, withActions ? 254f : 215f);
            ImGui.TableNextRow();
            int i = 0;
            if (withActions)
            {
                ImGui.TableSetColumnIndex(i++);
                DrawActions(ImGui.GetContentRegionAvail().X, latest, false);
            }
            ImGui.TableSetColumnIndex(i++);
            DrawRecent(ImGui.GetContentRegionAvail().X);
            ImGui.TableSetColumnIndex(i);
            DrawHelp(ImGui.GetContentRegionAvail().X);
            ImGui.EndTable();
        }
        ImGui.PopStyleVar(1);
    }

    private void DrawActions(float width, RecentRow? latest, bool horizontal)
    {
        if (BeginCard("##launcher-actions", width))
        {
            float inner = ImGui.GetContentRegionAvail().X;
            Gui.Title("Начало работы", 20f);
            if (latest is { } recent)
            {
                if (horizontal)
                    Gui.Colored(AmberText, Fit("Последний проект · " + recent.Name,inner,ImGui.GetFontSize()));
                else
                {
                    Gui.Colored(AmberText, "Последний проект");
                    Gui.Title(Fit(recent.Name,inner,18f),18f);
                }
                if (ImGui.IsItemHovered(ImGuiHoveredFlags.DelayShort))
                    ImGui.SetTooltip(recent.Project.Path);
                Gui.VSpace(5f);
            }
            else
            {
                Wrapped("Открой существующий проект или создай новый.", Gui.Muted, inner);
                Gui.VSpace(5f);
            }

            float primary = horizontal && latest is not null ? MathF.Min(226f, inner*.43f) : inner;
            const float gap = 8f;
            float secondary = horizontal ? (inner-(latest is not null ? primary+2f*gap : gap))*.5f : inner;
            if (latest is { } current)
            {
                if (PrimaryButton("Продолжить работу", primary, 44f))
                    QueueProject(current.Project.Path);
                if (horizontal) ImGui.SameLine(0f, gap);
            }
            if (Gui.Button("Открыть проект…", MathF.Max(1f,secondary), horizontal ? 44f : 37f))
                OpenExisting();
            if (horizontal) ImGui.SameLine(0f, gap);
            if (Gui.Button("+  Новый проект", MathF.Max(1f,secondary), horizontal ? 44f : 37f))
            {
                ResetForm();
                _creating = true;
                _error = null;
            }
        }
        if (Gui.Button("Перенести из Unity…", MathF.Max(1f, width), 37f))
            OpenMigration();
        ImGui.EndChild();
    }

    private void RefreshRecent()
    {
        double now = ImGui.GetTime();
        if (now < _nextRecentCheck)
            return;
        _nextRecentCheck = now + 2.0;
        _recentRows.Clear();
        var recent = _app.Settings.Recent;
        if (recent is null)
            return;
        // Внешний диск или удалённая папка не должны превращаться в основное действие.
        foreach (var project in recent.Where(p => p is not null && !string.IsNullOrWhiteSpace(p.Path)).OrderByDescending(p => p.LastOpened))
        {
            string name = string.IsNullOrWhiteSpace(project.Name)
                ? Path.GetFileName(Path.TrimEndingDirectorySeparator(project.Path)) : project.Name;
            _recentRows.Add(new RecentRow(project, string.IsNullOrWhiteSpace(name) ? "Проект" : name, IsAvailableProject(project.Path)));
        }
    }

    private static bool IsAvailableProject(string folder)
    {
        try
        {
            return ProjectFiles.IsProjectFolder(folder);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or SecurityException)
        {
            return false;
        }
    }

    private void QueueProject(string folder)
    {
        if (!IsAvailableProject(folder))
        {
            ShowError($"Проект больше недоступен: {folder}");
            _nextRecentCheck = 0;
            return;
        }
        _error = null;
        _app.OpenProject(folder);
    }

    private void DrawRecent(float width)
    {
        Gui.Title("Недавние проекты", 21f);
        Gui.Colored(Gui.Muted, _recentRows.Count == 0 ? "История пока пуста" : $"В истории: {_recentRows.Count}");
        Gui.VSpace(4f);
        if (_recentRows.Count == 0)
        {
            if (BeginCard("##launcher-empty", width))
            {
                Gui.Title("Здесь появятся твои проекты", 18f);
                Wrapped("Открой или создай проект. В следующий раз его можно будет выбрать здесь.", Gui.Muted, ImGui.GetContentRegionAvail().X);
            }
            ImGui.EndChild();
            return;
        }

        string? open = null;
        string? forget = null;
        foreach (var row in _recentRows)
        {
            ImGui.PushID(row.Project.Path);
            var action = DrawProjectCard(row, width);
            if (action == CardAction.Open)
                open = row.Project.Path;
            else if (action == CardAction.Forget)
                forget = row.Project.Path;
            ImGui.PopID();
        }
        if (forget is not null)
        {
            _app.Settings.Forget(forget);
            _nextRecentCheck = 0;
        }
        if (open is not null)
            QueueProject(open);
    }

    private enum CardAction { None, Open, Forget }

    private static CardAction DrawProjectCard(RecentRow row, float width)
    {
        width = MathF.Max(1f,width);
        const float height = 68f;
        var min = ImGui.GetCursorScreenPos();
        var size = new float2(width, height);
        bool clicked = ImGui.InvisibleButton("##recent-project"u8, in size);
        bool hovered = ImGui.IsItemHovered();
        var action = clicked && row.Exists ? CardAction.Open : CardAction.None;
        if (hovered && row.Exists)
            ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
        if (ImGui.BeginPopupContextItem())
        {
            if (ImGui.MenuItem("Открыть"u8, ""u8, false, row.Exists))
                action = CardAction.Open;
            if (ImGui.MenuItem("Показать в Проводнике"u8, ""u8, false, row.Exists))
                Shell.Reveal(row.Project.Path);
            ImGui.Separator();
            if (ImGui.MenuItem("Убрать из списка"u8))
                action = CardAction.Forget;
            ImGui.EndPopup();
        }
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.DelayShort))
        {
            string date = row.Project.LastOpened == default ? "" : $"\nОткрыт: {row.Project.LastOpened:dd.MM.yyyy HH:mm}";
            ImGui.SetTooltip(row.Project.Path + date + (row.Exists ? "" : "\nПапка недоступна"));
        }

        var draw = ImGui.GetWindowDrawList();
        var max = new float2(min.X + width, min.Y + height);
        bool highlight = (hovered || ImGui.IsItemFocused()) && row.Exists;
        draw.AddRectFilled(in min, in max, Gui.Rgba(highlight ? CardHover : CardFill), 8f);
        draw.AddRect(in min, in max, Gui.Rgba(highlight ? Amber : Stroke, highlight ? .76f : 1f), 8f);

        // Миниатюра не открывает ресурсы чужого проекта: нейтральная монограмма по сохранённому имени.
        float avatarSize = width >= 185f ? 40f : 30f;
        var avatarMin = new float2(min.X + 12f, min.Y + (height-avatarSize)*.5f);
        var avatarMax = new float2(avatarMin.X + avatarSize, avatarMin.Y + avatarSize);
        draw.AddRectFilled(in avatarMin, in avatarMax, Gui.Rgba(Amber, row.Exists ? .14f : .07f), 6f);
        string letter = StringInfo.GetNextTextElement(row.Name).ToUpperInvariant();
        var letterSize = TextSize(letter,21f);
        var letterPos = new float2(avatarMin.X + (avatarSize-letterSize.X)*.5f, avatarMin.Y + (avatarSize-letterSize.Y)*.5f);
        draw.AddText(default, 21f, in letterPos, Gui.Rgba(row.Exists ? AmberText : Gui.Muted), letter);

        var titlePos = new float2(avatarMax.X + 12f, min.Y + 12f);
        string dateLabel = row.Project.LastOpened != default && width >= 336f ? row.Project.LastOpened.ToString("dd.MM.yyyy") : "";
        float dateWidth = dateLabel.Length > 0 ? TextSize(dateLabel,14f).X + 10f : 0f;
        draw.AddText(default, 18f, in titlePos, Gui.Rgba(row.Exists ? Light : Gui.Muted), Fit(row.Name,max.X - titlePos.X - 12f - dateWidth,18f));
        if (dateLabel.Length > 0)
        {
            var datePos = new float2(max.X - dateWidth - 2f, min.Y + 15f);
            draw.AddText(default, 14f, in datePos, Gui.Rgba(Gui.Muted), dateLabel);
        }
        var pathPos = new float2(titlePos.X, min.Y + 37f);
        string path = row.Exists ? row.Project.Path : "Папка недоступна";
        draw.AddText(default, 14f, in pathPos, Gui.Rgba(row.Exists ? Gui.Muted : Gui.WarningColor), Fit(path,max.X-pathPos.X-12f,14f));
        return action;
    }

    private static void DrawHelp(float width)
    {
        bool compact = width < 236f;
        if (BeginCard("##launcher-quick-start", width))
        {
            float inner = ImGui.GetContentRegionAvail().X;
            Gui.Title("Быстрый старт", 19f);
            Gui.VSpace(4f);
            if (compact)
                Wrapped("Открой или создай проект. Сохрани сцену через Ctrl+S и нажми «Играть».", Light, inner);
            else
            {
                HelpLine("01", "Открой или создай проект.", inner);
                HelpLine("02", "Сохрани сцену: Ctrl+S.", inner);
                HelpLine("03", "Нажми «Играть» для проверки.", inner);
            }
        }
        ImGui.EndChild();
        Gui.VSpace(8f);
        // В низком окне ссылка не должна обрезаться нижним краем стартового меню.
        bool linkBeforeNews = ImGui.GetMainViewport().WorkSize.Y < 660f;
        if (linkBeforeNews)
        {
            DrawYoutubeLink(width, Shell.Open);
            Gui.VSpace(8f);
        }
        if (BeginCard("##launcher-whats-new", width))
        {
            float inner = ImGui.GetContentRegionAvail().X;
            Gui.Title("Что нового", 19f);
            Gui.VSpace(4f);
            if (compact)
                Wrapped("Сборка проверяется перед заменой. Копию предыдущей версии можно отключить.", Gui.Muted, inner);
            else
            {
                Gui.Colored(AmberText, "Проверка сборки");
                Wrapped("При сбое старая сборка остаётся.", Gui.Muted, inner);
                Gui.VSpace(4f);
                Gui.Colored(AmberText, "Копия по желанию");
                Wrapped("Копию можно отключить в окне сборки.", Gui.Muted, inner);
            }
        }
        ImGui.EndChild();
        if (!linkBeforeNews)
        {
            Gui.VSpace(8f);
            DrawYoutubeLink(width, Shell.Open);
        }
    }


    private static void DrawYoutubeLink(float width, Action<string> open)
    {
        const float height = 50f;
        width = MathF.Max(1f, width);
        var min = ImGui.GetCursorScreenPos();
        var max = new float2(min.X + width, min.Y + height);
        var fill = CardFill;
        var hover = CardHover;
        ImGui.PushStyleColor(ImGuiCol.Button, in fill);
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, in hover);
        ImGui.PushStyleColor(ImGuiCol.ButtonActive, in hover);
        ImGui.PushStyleVar(ImGuiStyleVar.FrameRounding, 8f);
        bool clicked = Gui.Button("##launcher-youtube", width, height);
        bool hovered = ImGui.IsItemHovered();
        bool focused = ImGui.IsItemFocused();
        ImGui.PopStyleVar(1);
        ImGui.PopStyleColor(3);

        var draw = ImGui.GetWindowDrawList();
        draw.AddRect(in min, in max, Gui.Rgba(hovered || focused ? Amber : Stroke), 8f);
        if (width >= 52f)
        {
            // Значок YouTube рисуется чётко в любом масштабе окна, без загрузки из сети.
            var iconMin = new float2(min.X + 12f, min.Y + 15f);
            var iconMax = new float2(iconMin.X + 28f, iconMin.Y + 20f);
            draw.AddRectFilled(in iconMin, in iconMax, Gui.Rgba(0.96f, 0.12f, 0.18f), 5f);
            var a = new float2(iconMin.X + 11f, iconMin.Y + 5.5f);
            var b = new float2(iconMin.X + 20f, iconMin.Y + 10f);
            var c = new float2(iconMin.X + 11f, iconMin.Y + 14.5f);
            draw.AddTriangleFilled(in a, in b, in c, Gui.Rgba(1f, 1f, 1f));

            var title = new float2(min.X + 49f, min.Y + 7f);
            draw.AddText(default, 16f, in title, Gui.Rgba(Light), Fit("One Owl Step", width - 59f, 16f));
            var subtitle = new float2(title.X, min.Y + 27f);
            draw.AddText(default, 13f, in subtitle, Gui.Rgba(Gui.Muted), Fit("YouTube", width - 59f, 13f));
        }

        if (hovered)
        {
            ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
            if (ImGui.IsItemHovered(ImGuiHoveredFlags.DelayShort))
                ImGui.SetTooltip("Открыть канал One Owl Step в браузере"u8);
        }
        if (clicked)
            open(YouTubeChannelUrl);
    }

    private static void HelpLine(string number, string text, float width)
    {
        Gui.Colored(AmberText,number);
        ImGui.SameLine(0f,10f);
        Wrapped(text,Light,MathF.Max(1f,width-31f));
    }

    private static bool BeginCard(string id, float width)
    {
        var padding = new float2(14f,12f);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, in padding);
        ImGui.PushStyleVar(ImGuiStyleVar.ChildRounding, 8f);
        var fill = CardFill;
        var stroke = Stroke;
        ImGui.PushStyleColor(ImGuiCol.ChildBg,in fill);
        ImGui.PushStyleColor(ImGuiCol.Border,in stroke);
        float2? size = new float2(MathF.Max(1f,width),0f);
        bool visible = ImGui.BeginChild(id, in size, ImGuiChildFlags.Borders | ImGuiChildFlags.AutoResizeY,
            ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse | ImGuiWindowFlags.NoSavedSettings);
        ImGui.PopStyleColor(2);
        ImGui.PopStyleVar(2);
        return visible;
    }

    private static void Wrapped(string text, float4 color, float width)
    {
        ImGui.PushTextWrapPos(ImGui.GetCursorPosX()+MathF.Max(1f,width));
        Gui.Colored(color,text);
        ImGui.PopTextWrapPos();
    }

    private static float2 TextSize(string text, float font)
    {
        ImGui.PushFont(default,font);
        var size = ImGui.CalcTextSize(text);
        ImGui.PopFont();
        return size;
    }

    private static string Fit(string text, float width, float font)
    {
        if (width <= 0f) return "";
        ImGui.PushFont(default,font);
        string result = text;
        if (ImGui.CalcTextSize(text).X > width)
        {
            const string tail = "…";
            if (ImGui.CalcTextSize(tail).X > width)
                result = "";
            else
            {
                var breaks = StringInfo.ParseCombiningCharacters(text);
                int low=0, high=breaks.Length-1;
                while (low < high)
                {
                    int middle = (low+high+1)/2;
                    if (ImGui.CalcTextSize(text[..breaks[middle]]+tail).X <= width) low=middle;
                    else high=middle-1;
                }
                result = text[..breaks[low]]+tail;
            }
        }
        ImGui.PopFont();
        return result;
    }

    private static bool PrimaryButton(string label, float width, float height)
    {
        var hover = new float4(1f,.77f,.43f,1f);
        var press = new float4(.88f,.58f,.26f,1f);
        ImGui.PushStyleColor(ImGuiCol.Text,in AmberInk);
        ImGui.PushStyleColor(ImGuiCol.Button,in Amber);
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered,in hover);
        ImGui.PushStyleColor(ImGuiCol.ButtonActive,in press);
        bool clicked = Gui.Button(label,MathF.Max(1f,width),height);
        ImGui.PopStyleColor(4);
        return clicked;
    }
}
