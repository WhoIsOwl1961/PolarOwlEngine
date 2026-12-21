using System.Text;

namespace OwlEditor;

internal static class Program
{
    // STA — для системного окна выбора папки (COM).
    [STAThread]
    private static int Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        if (args is ["--build-apk", var project])
        {
            Console.WriteLine(GameBuilder.AndroidPackage(Path.GetFullPath(project)).GetAwaiter().GetResult());
            return 0;
        }
        if (args is ["--check-templates", var root])
        {
            foreach (var template in ProjectTemplates.All)
            {
                bool mobile = template.Id.StartsWith("android-");
                var request = new NewProjectRequest("Тест " + template.Id, Path.GetFullPath(root), "Test", template,
                    mobile ? 720 : 1280, mobile ? 1280 : 720, false);
                if (ProjectCreator.Validate(request) is { } error) throw new InvalidOperationException(error);
                Console.WriteLine(ProjectCreator.Create(request));
            }
            return 0;
        }
        Directory.SetCurrentDirectory(AppContext.BaseDirectory); // imgui.ini и относительные пути — рядом с редактором
        bool check = args.Length > 0 && args[0] is "--check-3d" or "--check-performance" or "--benchmark";
        if (!check) EditorLog.Install();
        try
        {
            using var app = new EditorApp();
            using var presence = check ? null : EditorDiscordPresence.Start();
            // Можно сразу открыть проект: OwlEditor.exe "C:\Games\MyGame"
            app.Run(args.Length > 0 ? args[0] : null);
            return 0;
        }
        catch (Exception exception)
        {
            if (check) Console.Error.WriteLine(exception);
            EditorLog.Error("Редактор упал: " + exception);
            EditorLog.FlushToDisk();
            return 1;
        }
    }
}
