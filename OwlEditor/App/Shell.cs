using System.Diagnostics;

namespace OwlEditor;

/// <summary>Действия с Windows: открыть папку в Проводнике, файл в связанной программе.</summary>
internal static class Shell
{
    /// <summary>Открыть файл или папку так, как это сделал бы двойной клик в Проводнике.</summary>
    public static void Open(string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception exception)
        {
            EditorLog.Warning($"Не удалось открыть «{path}»: {exception.Message}");
        }
    }

    /// <summary>Показать файл (выделенным) или папку в Проводнике.</summary>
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
