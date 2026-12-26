using System.Diagnostics;

namespace OwlEditor;

/* Действия с Windows: открыть папку в Проводнике, файл в связанной программе. */
internal static class Shell
{
    /* Открыть файл или папку так, как это сделал бы двойной клик в Проводнике. */
    public static void Open(string path)
    {
        try
        {
            // Ассоциации .py и .js в Windows могут выполнить скрипт при открытии.
            if (ScriptLanguage.ForExtension(Path.GetExtension(path)) is { } language &&
                language != ScriptLanguage.Default && File.Exists(path))
            {
                string[] editors =
                [
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Microsoft VS Code", "Code.exe"),
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Microsoft VS Code", "Code.exe")
                ];
                string editor = editors.FirstOrDefault(File.Exists) ?? Path.Combine(Environment.SystemDirectory, "notepad.exe");
                Process.Start(new ProcessStartInfo(editor) { UseShellExecute = false, ArgumentList = { Path.GetFullPath(path) } });
                return;
            }
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception exception)
        {
            EditorLog.Warning($"Не удалось открыть «{path}»: {exception.Message}");
        }
    }

    /* Показать файл (выделенным) или папку в Проводнике. */
    public static void Reveal(string path)
    {
        try
        {
            if (File.Exists(path))
                Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\""));
            else if (Directory.Exists(path))
                Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\""));
        }
        catch (Exception exception)
        {
            EditorLog.Warning($"Не удалось открыть Проводник: {exception.Message}");
        }
    }
}
