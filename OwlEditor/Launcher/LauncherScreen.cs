using Brutal.ImGuiApi;
using float2 = Brutal.Numerics.float2;
using float4 = Brutal.Numerics.float4;

namespace OwlEditor;

/*
 * Стартовый экран: фирменная колонка и рабочая область выбора проекта.
 */
internal sealed partial class LauncherScreen : IDisposable
{
    private const float SidebarWidth = 320f;

    private static readonly (string Title, string Hint, int Width, int Height, bool PixelArt)[] Resolutions =
    [
        ("1280 × 720", "HD", 1280, 720, false),
        ("1920 × 1080", "Full HD", 1920, 1080, false),
        ("640 × 360", "пиксель-арт", 640, 360, true),
        ("320 × 180", "пиксель-арт", 320, 180, true),
        ("720 × 1280", "вертикально", 720, 1280, false),
    ];

    private readonly EditorApp _app;
    private Engine.Graphics.Texture? _brutalLogo;
    private readonly ImInputString _name = new(128);
    private readonly ImInputString _location = new(512);
    private readonly ImInputString _company = new(128);
    private bool _creating;
    private int _resolution, _template;
    private ScriptLanguage _language = ScriptLanguage.Default;
    private string? _error;
    private string? _formError;

    public LauncherScreen(EditorApp app)
    {
        _app = app;
        ResetForm();
        // Официальный логотип BRUTAL — тот же, что вшит в движок для заставки игр.
        try
        {
            using var stream = typeof(Engine.Game).Assembly.GetManifestResourceStream("Engine.Resources.BrutalLogo.png");
            if (stream is not null)
            {
                using var memory = new MemoryStream();
                stream.CopyTo(memory);
                _brutalLogo = Engine.Graphics.Texture.LoadFromMemory(memory.ToArray());
            }
        }
        catch (Exception exception)
        {
            EditorLog.Warning("Логотип BRUTAL не загружен: " + exception.Message);
        }
    }

    /* Показать ошибку (например, проект не открылся). */
    public void ShowError(string message)
    {
        _error = message;
        _creating = false;
    }

    /* Вернулись из проекта — показать список заново. */
    public void Refresh()
    {
        _creating = false;
        _error = null;
        _nextRecentCheck = 0;
    }

    public void Draw()
    {
        var viewport = ImGui.GetMainViewport();
        var position = viewport.WorkPos;
        var size = viewport.WorkSize;
        ImGui.SetNextWindowPos(in position);
        ImGui.SetNextWindowSize(in size);
        var padding = new float2(0f, 0f);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, in padding);
        var flags = ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoSavedSettings
            | ImGuiWindowFlags.NoBringToFrontOnFocus | ImGuiWindowFlags.NoDocking | ImGuiWindowFlags.NoBackground;
        bool open = ImGui.Begin("##launcher"u8, flags);
        ImGui.PopStyleVar(1);
        if (open)
        {
            float brandWidth = MathF.Min(Math.Clamp(size.X * .39f, 160f, SidebarWidth), MathF.Max(1f, size.X - 185f));
            DrawBackground(position, size, brandWidth);
            DrawBrand(position, size.Y, brandWidth);

            // Правая область прокручивается отдельно: оба фирменных блока остаются на месте.
            float margin = size.X >= 1080f ? 32f : 16f;
            float top = size.Y >= 640f ? 32f : 18f;
            var mainPosition = new float2(position.X + brandWidth + margin, position.Y + top);
            float2? mainSize = new float2(MathF.Max(1f, size.X - brandWidth - 2*margin), MathF.Max(1f, size.Y - 2*top));
            ImGui.SetCursorScreenPos(in mainPosition);
            var paneId = _showPreferences ? "##launcher-preferences"u8 : "##launcher-work"u8;
            if (ImGui.BeginChild(paneId, in mainSize, ImGuiChildFlags.None, ImGuiWindowFlags.NoSavedSettings))
            {
                if (_showPreferences)
                    DrawPreferences();
                else if (_migrating)
                    DrawMigration();
                else if (_creating)
                    DrawNewProject();
                else
                    DrawHome();
            }
            ImGui.EndChild();
        }
        ImGui.End();
    }

    private static void DrawBackground(float2 position, float2 size, float brandWidth)
    {
        var draw = ImGui.GetWindowDrawList();
        var max = new float2(position.X + size.X, position.Y + size.Y);
        uint top = (Gui.IsLightTheme ? Gui.Rgba(.955f, .971f, .99f) : Gui.Rgba(.083f, .091f, .108f)).AsUint();
        uint bottom = (Gui.IsLightTheme ? Gui.Rgba(.875f, .913f, .955f) : Gui.Rgba(.052f, .056f, .068f)).AsUint();
        draw.AddRectFilledMultiColor(in position, in max, top, top, bottom, bottom);

        // Сетка остаётся фоном и не затрагивает фирменную колонку.
        const float cell = 24f;
        var dot = Gui.IsLightTheme ? Gui.Rgba(.15f, .25f, .4f, .045f) : Gui.Rgba(1f, 1f, 1f, .024f);
        for (float y = position.Y + 12f; y < max.Y; y += cell)
        for (float x = position.X + brandWidth + 12f; x < max.X; x += cell)
        {
            var a = new float2(x, y);
            var b = new float2(x + 2f, y + 2f);
            draw.AddRectFilled(in a, in b, dot);
        }
    }

    private void DrawBrand(float2 position, float height, float width)
    {
        var draw = ImGui.GetWindowDrawList();
        var panelMax = new float2(position.X + width, position.Y + height);
        bool light = Gui.IsLightTheme;
        var brandMuted = light ? new float4(.32f,.39f,.48f,1f) : new float4(.6f,.62f,.68f,1f);
        var brandText = light ? Gui.Rgba(.15f,.21f,.31f) : Gui.Rgba(.89f,.95f,1f);
        var owlText = light ? Gui.Rgba(.51f,.31f,.095f) : Gui.Rgba(.93f,.69f,.32f);
        var rule = light ? Gui.Rgba(.19f,.28f,.42f,.18f) : Gui.Rgba(1f,1f,1f,.075f);
        draw.AddRectFilled(in position, in panelMax, light ? Gui.Rgba(.936f,.954f,.980f) : Gui.Rgba(.095f,.10f,.118f));
        var lineMin = new float2(panelMax.X - 1f, position.Y);
        draw.AddRectFilled(in lineMin, in panelMax, rule);

        // Фирменная колонка Polar Owl Engine; логотип BRUTAL оставляем без изменений.
        const string subtitle = "2D-движок на C# · BRUTAL";
        float naturalWidth = MathF.Max(214f, ImGui.CalcTextSize(subtitle).X + 24f);
        float scale = MathF.Max(.15f, MathF.Min(1f, MathF.Min(height / 560f, width / naturalWidth)));
        float font = ImGui.GetFontSize()*scale;
        float time = (float)ImGui.GetTime();
        float centerX = position.X + width / 2f;
        float owlPixel = 5f*scale;
        float bob = MathF.Round(MathF.Sin(time * 2f) * 1.5f*scale);
        var owlTopLeft = new float2(MathF.Round(centerX - Gui.OwlCells / 2f * owlPixel), position.Y + 40f*scale + bob);
        Gui.DrawPixelOwl(draw, owlTopLeft, owlPixel, time);

        float letterPixel = 4f*scale;
        float polarWidth = Gui.PixelTextWidth("POLAR", letterPixel);
        float totalWidth = polarWidth + 3f * letterPixel + Gui.PixelTextWidth("OWL", letterPixel);
        float textX = MathF.Round(centerX - totalWidth / 2f);
        float textY = position.Y + 62f*scale + Gui.OwlRows * owlPixel;
        Gui.DrawPixelText(draw, new float2(textX, textY), letterPixel, "POLAR", brandText, drawShadow: !light);
        Gui.DrawPixelText(draw, new float2(textX + polarWidth + 3f * letterPixel, textY), letterPixel, "OWL", owlText, drawShadow: !light);

        float smallPixel = 2f*scale;
        const string engine = "E N G I N E";
        float engineWidth = Gui.PixelTextWidth(engine, smallPixel);
        float engineY = textY + 7f * letterPixel + 10f*scale;
        Gui.DrawPixelText(draw, new float2(MathF.Round(centerX - engineWidth / 2f), engineY), smallPixel, engine, Gui.Rgba(brandMuted), drawShadow: !light);

        float y = engineY + 7f * smallPixel + 16f*scale;
        CenteredText(subtitle, centerX, y, brandMuted, font);
        y += 26f*scale;
        string version = $"v{EditorApp.Version}";
        float versionWidth = TextSize(version,font).X + 16f*scale;
        var pillMin = new float2(centerX - versionWidth / 2f, y);
        var pillMax = new float2(centerX + versionWidth / 2f, y + 22f*scale);
        draw.AddRectFilled(in pillMin, in pillMax, Gui.Rgba(Gui.Accent, 0.15f), 11f*scale);
        var versionPosition = new float2(pillMin.X + 8f*scale, y + 2f*scale);
        draw.AddText(default, font, in versionPosition, owlText, version);

        // Логотип BRUTAL без перекраски и обрезки; масштабируем с сохранением пропорций.
        float bottom = position.Y + height - 64f*scale;
        float logoWidth = MathF.Min(200f*scale, MathF.Max(1f,width - 52f*scale));
        float logoHeight = _brutalLogo is { } brand ? logoWidth * brand.Height / brand.Width : 0f;
        float logoTop = bottom - logoHeight - 26f*scale;
        if (_brutalLogo is { } logo)
        {
            CenteredText("работает на", centerX, logoTop - 26f*scale, brandMuted, font);
            var logoMin = new float2(MathF.Round(centerX - logoWidth / 2f), MathF.Round(logoTop));
            var logoMax = new float2(logoMin.X + logoWidth, logoMin.Y + logoHeight);
            if (light)
            {
                // На светлом фоне белую часть официального знака защищает контрастная подложка.
                var plaqueMin = new float2(logoMin.X - 12f*scale, logoMin.Y - 6f*scale);
                var plaqueMax = new float2(logoMax.X + 12f*scale, logoMax.Y + 6f*scale);
                draw.AddRectFilled(in plaqueMin, in plaqueMax, Gui.Rgba(.12f,.15f,.20f), 5f*scale);
            }
            draw.AddImage(Gui.Texture(logo.GlId), in logoMin, in logoMax);
            var separatorMin = new float2(position.X + 28f*scale, bottom - 12f*scale);
            var separatorMax = new float2(panelMax.X - 28f*scale, bottom - 11f*scale);
            draw.AddRectFilled(in separatorMin, in separatorMax, rule);
        }

        var sdk = _app.SdkVersion;
        (float4 dotColor, string sdkText) = !sdk.IsCompleted
            ? (brandMuted, "Проверяю .NET SDK…")
            : sdk.IsCompletedSuccessfully && sdk.Result is { } sdkVersion
                ? (Gui.GoodColor, $".NET SDK {sdkVersion}")
                : (Gui.ErrorColor, ".NET SDK не найден");
        var dotCenter = new float2(position.X + 34f*scale, bottom + 9f*scale);
        draw.AddCircleFilled(in dotCenter, 4f*scale, Gui.Rgba(dotColor), 12);
        var sdkPosition = new float2(position.X + 46f*scale, bottom);
        draw.AddText(default, font, in sdkPosition, Gui.Rgba(brandMuted), sdkText);
        var studioPosition = new float2(position.X + 28f*scale, bottom + 26f*scale);
        draw.AddText(default, font, in studioPosition, Gui.Rgba(brandMuted), "© One Owl Step"u8);

        float buttonHeight = 32f*scale;
        float buttonWidth = MathF.Max(1f, MathF.Min(width - 24f*scale, 144f*scale));
        float buttonY = MathF.Round(pillMax.Y + 16f*scale);
        var buttonPosition = new float2(MathF.Round(centerX - buttonWidth / 2f), buttonY);
        ImGui.SetCursorScreenPos(in buttonPosition);
        if (Gui.Button("##brand-preferences", buttonWidth, buttonHeight) && !_showPreferences)
            OpenPreferences();
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.DelayShort))
            ImGui.SetTooltip("Настройки приложения"u8);

        // Значок шестерёнки рисуется вектором: не зависит от набора символов шрифта.
        float buttonFont = MathF.Max(9f, font);
        string label = Fit("Настройки", buttonWidth - 31f*scale, buttonFont);
        var labelSize = TextSize(label, buttonFont);
        float itemsWidth = label.Length > 0 ? labelSize.X + 24f*scale : 16f*scale;
        float offset = MathF.Max(0f, (buttonWidth - itemsWidth) / 2f);
        var gearCenter = new float2(buttonPosition.X + offset + 8f*scale, buttonY + buttonHeight / 2f);
        uint buttonInk = Gui.Rgba(Gui.TextColor).AsUint();
        draw.AddCircle(in gearCenter, 5.2f*scale, buttonInk, 16, 1.6f*scale);
        for (int tooth = 0; tooth < 8; tooth++)
        {
            float angle = tooth * MathF.PI / 4f;
            float x = MathF.Cos(angle)*scale, z = MathF.Sin(angle)*scale;
            var inner = new float2(gearCenter.X + x*5.1f, gearCenter.Y + z*5.1f);
            var outer = new float2(gearCenter.X + x*7.0f, gearCenter.Y + z*7.0f);
            draw.AddLine(in inner, in outer, buttonInk, 1.6f*scale);
        }
        if (label.Length > 0)
        {
            var labelPosition = new float2(buttonPosition.X + offset + 24f*scale, buttonY + (buttonHeight - labelSize.Y) / 2f);
            draw.AddText(default, buttonFont, in labelPosition, buttonInk, label);
        }
    }

    private static void CenteredText(string text, float centerX, float y, float4 color, float font)
    {
        float width = TextSize(text,font).X;
        var position = new float2(MathF.Round(centerX - width / 2f), y);
        ImGui.GetWindowDrawList().AddText(default, font, in position, Gui.Rgba(color), text);
    }

    // ---------- Новый проект ----------

    private void ResetForm()
    {
        _name.SetValue("Моя игра".AsSpan());
        string location = _app.Settings.ProjectFolderForNewProject;
        _location.SetValue(location.AsSpan());
        _company.SetValue((_app.Settings.DefaultStudio ?? _app.Settings.LastCompany ?? "One Owl Step").AsSpan());
        _template = _resolution = 0;
        _language = ScriptLanguage.Default;
        _formError = null;
    }

    private void DrawNewProject()
    {
        if (Gui.Button("← К списку проектов", 206f, 32f))
        {
            _creating = false;
            return;
        }
        Gui.VSpace(6f);
        Gui.Title("Новый проект", 28f);
        float available = ImGui.GetContentRegionAvail().X;
        int tabColumns = available >= 584 ? 4 : available >= 320 ? 2 : 1;
        float tabWidth = MathF.Min(154, MathF.Max(1,(available - (tabColumns-1)*8f) / tabColumns));
        for (int i = 0; i < ProjectTemplates.All.Count; i++)
        {
            if (i % tabColumns != 0) ImGui.SameLine(0, 8);
            var label = ProjectTemplates.All[i].Title;
            if (i == _template ? PrimaryButton(label,tabWidth,38) : Gui.Button(label,tabWidth,38))
            {
                if (i != _template)
                {
                    if (_name.ToString() == (_template == 2 ? "Моё приложение" : "Моя игра"))
                        _name.SetValue((i == 2 ? "Моё приложение" : "Моя игра").AsSpan());
                    _template = i;
                    _resolution = i >= 2 ? Resolutions.Length-1 : 0;
                    _formError = null;
                }
            }
        }
        Wrapped(ProjectTemplates.All[_template].Description, Gui.Muted, available);
        Gui.VSpace(16f);

        float formWidth = MathF.Min(640f, ImGui.GetContentRegionAvail().X);

        Field("Язык программирования");
        bool android = ProjectTemplates.All[_template].Id.StartsWith("android-");
        if (android)
        {
            Wrapped("C# · общий код предпросмотра и APK", Gui.Muted, formWidth);
        }
        else
        {
            ImGui.SetNextItemWidth(formWidth);
            if (ImGui.BeginCombo("##script-language"u8, _language.Name))
            {
                foreach (var language in ScriptLanguage.All)
                {
                    bool selected = language == _language;
                    if (ImGui.Selectable(language.Name, selected))
                    {
                        _language = language;
                        _formError = null;
                    }
                    if (selected) ImGui.SetItemDefaultFocus();
                }
                ImGui.EndCombo();
            }
            Wrapped(_language.Hint, Gui.Muted, formWidth);
        }
        Gui.VSpace(6f);
        Field("Название");
        ImGui.SetNextItemWidth(formWidth);
        ImGui.InputText("##name"u8, _name);
        Gui.VSpace(6f);

        Field("Папка");
        bool folderInline = formWidth >= 276f;
        ImGui.SetNextItemWidth(folderInline ? formWidth - 108f : formWidth);
        ImGui.InputText("##location"u8, _location);
        if (folderInline) ImGui.SameLine();
        if (Gui.Button("Обзор…", 100f))
        {
            string? picked = NativeDialogs.PickFolder("Где создать проект", _location.ToString(), 0);
            if (picked is not null)
                _location.SetValue(picked.AsSpan());
        }
        string name = _name.ToString().Trim();
        string location = _location.ToString().Trim();
        if (name.Length > 0 && location.Length > 0)
            Gui.Colored(Gui.Muted, Fit(Path.Combine(location, ProjectCreator.ToFolderName(name)), formWidth, ImGui.GetFontSize()));
        Gui.VSpace(6f);

        Field("Студия");
        ImGui.SetNextItemWidth(formWidth);
        ImGui.InputTextWithHint("##company"u8, "автор или студия — для заставки и сохранений"u8, _company);
        Gui.VSpace(10f);

        Field(_template >= 2 ? "Разрешение предпросмотра" : "Разрешение");
        DrawResolutionPills(formWidth);
        Gui.VSpace(22f);

        if (_formError is not null)
        {
            Wrapped(_formError, Gui.ErrorColor, formWidth);
            Gui.VSpace(6f);
        }
        if (PrimaryButton("Создать проект", MathF.Min(220f,formWidth), 44f))
            Create();
        if (formWidth >= 350f) ImGui.SameLine();
        if (Gui.Button("Отмена", MathF.Min(120f, formWidth), 44f))
            _creating = false;
    }

    private static void Field(string label)
    {
        Gui.Colored(Gui.TextColor, label);
    }

    /* Разрешения — карточками в ряд: размер крупно, подпись мелко. */
    private void DrawResolutionPills(float width)
    {
        int columns = Math.Clamp((int)((width+8f)/126f),1,Resolutions.Length);
        float pillWidth = MathF.Min(150f, MathF.Max(1f,(width - 8f * (columns - 1)) / columns));
        const float pillHeight = 52f;
        var draw = ImGui.GetWindowDrawList();
        for (int i = 0; i < Resolutions.Length; i++)
        {
            if (i % columns != 0)
                ImGui.SameLine(0f, 8f);
            var (title, hint, _, _, pixelArt) = Resolutions[i];
            ImGui.PushID(i);
            var min = ImGui.GetCursorScreenPos();
            var size = new float2(pillWidth, pillHeight);
            if (ImGui.InvisibleButton("##res"u8, in size))
                _resolution = i;
            bool hovered = ImGui.IsItemHovered();
            bool selected = i == _resolution;
            var max = new float2(min.X + pillWidth, min.Y + pillHeight);
            var fill = selected ? Gui.Rgba(Gui.Accent, 0.23f)
                : Gui.IsLightTheme ? (hovered ? Gui.Rgba(.86f,.91f,.97f) : Gui.Rgba(.95f,.97f,1f))
                : hovered ? Gui.Rgba(.17f,.175f,.2f) : Gui.Rgba(.13f,.135f,.16f);
            draw.AddRectFilled(in min, in max, fill, 7f);
            draw.AddRect(in min, in max, selected ? Gui.Rgba(Gui.Accent) : Gui.Rgba(1f, 1f, 1f, 0.07f), 7f, ImDrawFlags.None, selected ? 2f : 1f);
            var titlePosition = new float2(min.X + 12f, min.Y + 8f);
            draw.AddText(default, 17f, in titlePosition, selected ? Gui.Rgba(Gui.AccentText) : Gui.Rgba(Gui.TextColor), title);
            var hintPosition = new float2(min.X + 12f, min.Y + 29f);
            draw.AddText(in hintPosition, Gui.Rgba(Gui.Muted), pixelArt ? "▦ " + hint : hint);
            ImGui.PopID();
        }
    }

    private void Create()
    {
        var (_, _, width, height, pixelArt) = Resolutions[_resolution];
        var request = new NewProjectRequest(
            _name.ToString().Trim(),
            _location.ToString().Trim(),
            _company.ToString().Trim(),
            ProjectTemplates.All[_template],
            width, height, pixelArt, _template >= 2 ? "C#" : _language.Name);
        _formError = ProjectCreator.Validate(request);
        if (_formError is not null)
            return;
        try
        {
            string folder = ProjectCreator.Create(request);
            _app.Settings.LastLocation = request.Location;
            _app.Settings.LastCompany = request.Company;
            _app.Settings.Save();
            _creating = false;
            _app.OpenProject(folder);
        }
        catch (Exception exception)
        {
            _formError = "Не удалось создать проект: " + exception.Message;
            EditorLog.Error(_formError);
        }
    }

    private void OpenExisting()
    {
        string start = _app.Settings.ProjectFolderForOpen;
        string? folder = NativeDialogs.PickFolder("Папка проекта (где лежит project.owl или .csproj)", start, 0);
        if (folder is null)
            return;
        if (!IsAvailableProject(folder))
        {
            _error = $"В папке «{folder}» нет проекта (project.owl или .csproj).";
            _creating = false;
            return;
        }
        _error = null;
        _app.OpenProject(folder);
    }

    public void Dispose()
    {
        _brutalLogo?.Dispose();
        _brutalLogo = null;
    }
}
