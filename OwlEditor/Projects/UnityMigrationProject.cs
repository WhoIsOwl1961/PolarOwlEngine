namespace OwlEditor;

/* Обычный шаблон редактора используется и в мастере переноса; никаких сторонних сборок. */
internal static class UnityMigrationProject
{
    internal static UnityMigration.Result Import(string source, string destination, string name, string company, bool trustScripts = false)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("Впиши название проекта.");
        var info = UnityMigration.ReadInfo(source) with { Name = name, Company = company };
        return UnityMigration.Import(source, destination, ProjectCreator.ToFolderName(name), info, (staging, settings) =>
        {
            var request = new NewProjectRequest(settings.Name, staging, settings.Company,
                ProjectTemplates.All.First(t => t.Id == "empty"), settings.Width, settings.Height, false, "C#");
            if (ProjectCreator.Validate(request) is { } error) throw new InvalidOperationException(error);
            return ProjectCreator.Create(request);
        }, trustScripts);
    }
}
