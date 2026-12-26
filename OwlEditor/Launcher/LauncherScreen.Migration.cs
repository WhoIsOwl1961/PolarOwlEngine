using Brutal.ImGuiApi;

namespace OwlEditor;

internal sealed partial class LauncherScreen
{
    private bool _migrating;
    private bool _trustUnityScripts;
    private readonly ImInputString _unitySource = new(1024);
    private readonly ImInputString _migrationName = new(128);
    private readonly ImInputString _migrationLocation = new(1024);
    private readonly ImInputString _migrationCompany = new(128);
    private UnityMigration.ProjectInfo? _migrationInfo;
    private Task<UnityMigration.Result>? _migrationTask;
    private UnityMigration.Result? _migrationResult;
    private string? _migrationError;

    private void OpenMigration()
    {
        _migrating = true;
        _trustUnityScripts = false;
        _creating = false;
        _error = _migrationError = null;
        _migrationInfo = null;
        _migrationResult = null;
        _unitySource.SetValue("".AsSpan());
        _migrationName.SetValue("Новый проект".AsSpan());
        _migrationLocation.SetValue(_app.Settings.ProjectFolderForNewProject.AsSpan());
        _migrationCompany.SetValue("".AsSpan());
    }

    private void DrawMigration()
    {
        float width = MathF.Min(680f, ImGui.GetContentRegionAvail().X);
        if (_migrationTask is { } task)
        {
            if (!task.IsCompleted)
            {
                Gui.Title("Перенос проекта Unity", 28f);
                Wrapped("Копирую ресурсы, восстанавливаю сцены и готовлю отчёт. Исходный проект не изменяется.", Gui.Muted, width);
                return;
            }
            _migrationTask = null;
            if (task.IsCompletedSuccessfully) _migrationResult = task.Result;
            else _migrationError = task.Exception?.GetBaseException().Message ?? "Перенос прерван.";
        }
        if (Gui.Button("← К списку проектов", MathF.Min(width, 206f), 32f))
        {
            _migrating = false;
            return;
        }
        Gui.VSpace(8f);
        Gui.Title("Перенос проекта Unity", 28f);
        Wrapped("2D · отдельный проект Polar Owl Engine. Ресурсы, сцены, простые префабы и C#-скрипты переносятся; скрипты анализируются компилятором без исполнения.", Gui.Muted, width);
        Gui.VSpace(12f);
        if (_migrationResult is { } result)
        {
            Gui.Colored(Gui.GoodColor, "Проект создан");
            Wrapped(result.Folder, Gui.Muted, width);
            Wrapped($"Сцен: {result.Scenes} · объектов: {result.Objects} · спрайтов: {result.Sprites} · ресурсов: {result.Assets} · префабов: {result.Prefabs} · C#: {result.AdaptedScripts}/{result.Scripts} совместимых, {result.ConnectedScripts} подключено", Gui.TextColor, width);
            Gui.VSpace(8f);
            Wrapped("Исходники UnitySource сохранены. Адаптированный код в UnityAdapted исключён из сборки; только при доверии совместимые файлы подключены к Scripts/UnityMigrated. Проверь отчёт и поведение игры.", Gui.Muted, width);
            Gui.VSpace(8f);
            if (Gui.Button("Открыть отчёт", MathF.Min(width, 200f), 38f)) Shell.Open(result.Report);
            if (Gui.Button("Показать папку проекта", MathF.Min(width, 220f), 38f)) Shell.Reveal(result.Folder);
            if (PrimaryButton("Открыть проект", MathF.Min(width, 220f), 42f))
            {
                _migrating = false;
                QueueProject(result.Folder);
            }
            return;
        }
        Field("1. Исходный проект Unity");
        ImGui.SetNextItemWidth(width);
        ImGui.InputText("##unity-source"u8, _unitySource);
        if (Gui.Button("Выбрать папку Unity…", MathF.Min(width, 220f)))
        {
            string? source = NativeDialogs.PickFolder("Папка проекта Unity", _unitySource.ToString(), 0);
            if (source is not null)
            {
                _unitySource.SetValue(source.AsSpan());
                ReadMigrationInfo();
            }
        }
        if (Gui.Button("Прочитать настройки", MathF.Min(width, 220f))) ReadMigrationInfo();
        if (_migrationInfo is { } info)
            Wrapped($"Исходное разрешение: {info.Width} × {info.Height}", Gui.Muted, width);
        Gui.VSpace(10f);
        Field("2. Название нового проекта");
        ImGui.SetNextItemWidth(width);
        ImGui.InputText("##migration-name"u8, _migrationName);
        Field("Папка назначения (не внутри Unity)");
        ImGui.SetNextItemWidth(width);
        ImGui.InputText("##migration-location"u8, _migrationLocation);
        if (Gui.Button("Выбрать место…", MathF.Min(width, 200f)))
        {
            string? folder = NativeDialogs.PickFolder("Где создать новый проект", _migrationLocation.ToString(), 0);
            if (folder is not null) _migrationLocation.SetValue(folder.AsSpan());
        }
        Field("Студия");
        ImGui.SetNextItemWidth(width);
        ImGui.InputText("##migration-company"u8, _migrationCompany);
        Gui.VSpace(10f);
        Wrapped("3. Мастер перенесёт объекты, иерархию, простые префабы, спрайты, камеру и проверит адаптацию C#. Неподдерживаемые API и компоненты перечислит в Unity-Migration.md.", Gui.Muted, width);
        ImGui.Checkbox("Подключить проверенные C#-скрипты (доверенный проект)"u8, ref _trustUnityScripts);
        Wrapped("По умолчанию выключено. При включении прошедший компиляцию код может исполняться после открытия проекта или запуска игры. Включай только для собственного или доверенного исходного кода.", Gui.Muted, width);
        if (_migrationError is not null) Wrapped(_migrationError, Gui.ErrorColor, width);
        if (PrimaryButton("Начать перенос", MathF.Min(width, 220f), 44f)) StartMigration();
    }

    private void ReadMigrationInfo()
    {
        try
        {
            var info = UnityMigration.ReadInfo(_unitySource.ToString().Trim());
            _migrationInfo = info;
            _migrationName.SetValue((info.Name + " Polar Owl").AsSpan());
            _migrationCompany.SetValue(info.Company.AsSpan());
            _migrationError = null;
        }
        catch (Exception exception) { _migrationInfo = null; _migrationError = exception.Message; }
    }

    private void StartMigration()
    {
        string source = _unitySource.ToString().Trim(), destination = _migrationLocation.ToString().Trim();
        string name = _migrationName.ToString().Trim(), company = _migrationCompany.ToString().Trim();
        if (string.IsNullOrWhiteSpace(name)) { _migrationError = "Впиши название проекта."; return; }
        try
        {
            _migrationError = null;
            // Запрос полностью сформирован в потоке интерфейса; файловая работа не блокирует окно.
            bool trustScripts = _trustUnityScripts;
            _migrationTask = Task.Run(() => UnityMigrationProject.Import(source, destination, name, company, trustScripts));
        }
        catch (Exception exception) { _migrationError = exception.Message; }
    }
}
