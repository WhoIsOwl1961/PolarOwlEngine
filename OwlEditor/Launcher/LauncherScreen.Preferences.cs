using Brutal.ImGuiApi;

namespace OwlEditor;

internal sealed partial class LauncherScreen
{
    private static readonly EditorTheme[] Themes = [EditorTheme.Dark, EditorTheme.Light, EditorTheme.System];
    private bool _showPreferences;
    private readonly ImInputString _defaultFolder = new(2048);
    private readonly ImInputString _defaultStudio = new(512);
    private EditorTheme _selectedTheme;
    private string? _preferencesMessage;
    private bool _preferencesError;

    private void OpenPreferences()
    {
        _defaultFolder.SetValue((_app.Settings.DefaultProjectFolder ?? "").AsSpan());
        _defaultStudio.SetValue((_app.Settings.DefaultStudio ?? "").AsSpan());
        _selectedTheme = _app.Settings.Theme;
        _preferencesMessage = null;
        _preferencesError = false;
        _creating = false;
        _showPreferences = true;
    }

    private void DrawPreferences()
    {
        float width = MathF.Max(1f, MathF.Min(640f, ImGui.GetContentRegionAvail().X));
        if (Gui.Button("← К списку проектов", MathF.Min(206f, width), 34f))
        {
            _showPreferences = false;
            ImGui.SetScrollY(0);
            return;
        }

        Gui.VSpace(8f);
        Gui.Title("Настройки приложения", width >= 440f ? 31f : 24f);
        Wrapped("Эти параметры относятся к редактору, а не к открываемым играм.", Gui.Muted, width);
        Gui.VSpace(8f);

        if (BeginCard("##launcher-preferences-projects", width))
        {
            float inner = MathF.Max(1f, ImGui.GetContentRegionAvail().X);
            Gui.Title("Новые проекты", 19f);
            Field("Папка для новых проектов");
            bool inline = inner >= 300f;
            ImGui.SetNextItemWidth(inline ? inner - 108f : inner);
            ImGui.InputTextWithHint("##default-project-folder"u8, "Запоминать последнюю папку"u8, _defaultFolder);
            if (inline) ImGui.SameLine();
            if (Gui.Button("Обзор…", MathF.Min(100f, inner)))
            {
                string start = _defaultFolder.ToString().Trim();
                if (!Directory.Exists(start)) start = _app.Settings.ProjectFolderForNewProject;
                if (!Directory.Exists(start)) start = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
                if (NativeDialogs.PickFolder("Папка для новых проектов", start, 0) is { } folder)
                    _defaultFolder.SetValue(folder.AsSpan());
            }
            Wrapped("Оставь пустым, чтобы редактор запоминал последнюю папку. Уже созданные проекты не перемещаются.", Gui.Muted, inner);
            Gui.VSpace(3f);
            Field("Имя студии по умолчанию");
            ImGui.SetNextItemWidth(inner);
            ImGui.InputTextWithHint("##default-project-studio"u8, "Запоминать последнюю студию"u8, _defaultStudio);
        }
        ImGui.EndChild();

        Gui.VSpace(8f);
        if (BeginCard("##launcher-preferences-interface", width))
        {
            float inner = MathF.Max(1f, ImGui.GetContentRegionAvail().X);
            Gui.Title("Интерфейс", 19f);
            Field("Цветовая тема");
            ImGui.SetNextItemWidth(MathF.Min(220f, inner));
            if (ImGui.BeginCombo("##launcher-theme"u8, ThemeName(_selectedTheme)))
            {
                foreach (var theme in Themes)
                {
                    bool selected = theme == _selectedTheme;
                    if (ImGui.Selectable(ThemeName(theme), selected))
                        _selectedTheme = theme;
                    if (selected) ImGui.SetItemDefaultFocus();
                }
                ImGui.EndCombo();
            }
            Field("Язык интерфейса");
            ImGui.SetNextItemWidth(MathF.Min(220f, inner));
            if (ImGui.BeginCombo("##launcher-language"u8, "Русский"u8))
            {
                ImGui.Selectable("Русский"u8, true);
                ImGui.SetItemDefaultFocus();
                ImGui.EndCombo();
            }
        }
        ImGui.EndChild();

        Gui.VSpace(8f);
        if (PrimaryButton("Сохранить настройки", MathF.Min(214f, width), 38f))
            SavePreferences();
        if (_preferencesMessage is not null)
        {
            bool inline = width >= 440f;
            if (inline) ImGui.SameLine(0f, 10f);
            Wrapped(_preferencesMessage, _preferencesError ? Gui.ErrorColor : Gui.GoodColor,
                inline ? width - 224f : width);
        }
    }

    private static string ThemeName(EditorTheme theme) => theme switch
    {
        EditorTheme.Light => "Светлая",
        EditorTheme.System => "Как в системе",
        _ => "Тёмная",
    };

    private void SavePreferences()
    {
        string folder = _defaultFolder.ToString().Trim();
        if (folder.Length > 0)
        {
            try
            {
                if (!Path.IsPathFullyQualified(folder) || folder.IndexOfAny(Path.GetInvalidPathChars()) >= 0)
                    throw new ArgumentException();
                folder = Path.GetFullPath(folder);
            }
            catch (Exception exception) when (exception is ArgumentException or NotSupportedException or IOException)
            {
                _preferencesError = true;
                _preferencesMessage = "Укажи полный путь к папке, например C:\\Projects, или оставь поле пустым.";
                return;
            }
        }
        string studio = _defaultStudio.ToString().Trim();
        var settings = _app.Settings;
        var old = (settings.DefaultProjectFolder, settings.DefaultStudio, settings.Theme);
        settings.DefaultProjectFolder = folder.Length == 0 ? null : folder;
        settings.DefaultStudio = studio.Length == 0 ? null : studio;
        settings.Theme = _selectedTheme;
        _preferencesError = !settings.TrySave();
        if (_preferencesError)
            (settings.DefaultProjectFolder, settings.DefaultStudio, settings.Theme) = old;
        else
            Gui.ApplyTheme(settings.Theme);
        _preferencesMessage = _preferencesError
            ? "Не удалось записать настройки. Подробности в журнале редактора."
            : "Настройки сохранены.";
    }
}

