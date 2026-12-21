using System.Diagnostics;
using System.Text;

namespace OwlEditor;

/// <summary>Итог запуска dotnet.</summary>
internal sealed record DotnetResult(bool Success, int ErrorCount, int WarningCount, TimeSpan Duration);

/// <summary>
/// Запуск dotnet build / publish в фоне. Ошибки и предупреждения читаются из файла журнала MSBuild
/// в UTF-8 (в нём точно не будет «кракозябр» на русской Windows) и уходят в консоль редактора.
/// </summary>
internal static class DotnetRunner
{
    /// <summary>dotnet есть на компьютере (идёт вместе с Visual Studio).</summary>
    public static async Task<string?> GetSdkVersionAsync()
    {
        try
        {
            var info = new ProcessStartInfo("dotnet", "--version")
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            using var process = Process.Start(info);
            if (process is null)
                return null;
            string output = await process.StandardOutput.ReadToEndAsync();
            await process.WaitForExitAsync();
            return process.ExitCode == 0 ? output.Trim() : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>
    /// Запустить dotnet с аргументами. logFile — куда MSBuild пишет ошибки (UTF-8).
    /// Строки с ошибками и предупреждениями попадают в консоль редактора по ходу сборки.
    /// </summary>
    public static async Task<DotnetResult> RunAsync(IEnumerable<string> arguments, string workingDirectory, string logFile, CancellationToken cancellation = default)
    {
        var started = DateTime.Now;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(logFile)!);
            if (File.Exists(logFile))
                File.Delete(logFile);
        }
        catch (Exception)
        {
            // не страшно: журнал перезапишется
        }

        var info = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = workingDirectory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        foreach (string argument in arguments)
            info.ArgumentList.Add(argument);
        info.ArgumentList.Add("-nologo");
        info.ArgumentList.Add("-nodeReuse:false"); // не оставлять фоновые процессы MSBuild, держащие файлы
        info.ArgumentList.Add("-consoleLoggerParameters:NoSummary");
        info.ArgumentList.Add($"-fileLoggerParameters:LogFile={logFile};Encoding=UTF-8;Verbosity=minimal");
        info.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1";
        info.Environment["DOTNET_NOLOGO"] = "1";
        info.Environment["DOTNET_SKIP_FIRST_TIME_EXPERIENCE"] = "1";

        int errors = 0;
        int warnings = 0;
        try
        {
            using var process = new Process { StartInfo = info };
            // Вывод консоли нужно вычитывать, иначе процесс встанет, когда буфер заполнится.
            process.OutputDataReceived += (_, _) => { };
            process.ErrorDataReceived += (_, _) => { };
            if (!process.Start())
                return new DotnetResult(false, 1, 0, DateTime.Now - started);
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            try
            {
                await process.WaitForExitAsync(cancellation);
            }
            catch (OperationCanceledException)
            {
                try
                {
                    process.Kill(entireProcessTree: true);
                }
                catch (Exception)
                {
                }
                EditorLog.Warning("Сборка отменена.");
                return new DotnetResult(false, 0, 0, DateTime.Now - started);
            }

            if (File.Exists(logFile))
            {
                var seen = new HashSet<string>();
                foreach (string line in await File.ReadAllLinesAsync(logFile, Encoding.UTF8))
                {
                    bool isError = line.Contains(": error ", StringComparison.Ordinal);
                    bool isWarning = line.Contains(": warning ", StringComparison.Ordinal);
                    if (!isError && !isWarning)
                        continue;
                    if (!seen.Add(line.Trim()))
                        continue; // MSBuild повторяет ошибки в конце — показываем по разу
                    if (isError)
                        errors++;
                    else
                        warnings++;
                    EditorLog.AddBuildLine(line);
                }
            }
            bool success = process.ExitCode == 0;
            if (!success && errors == 0)
                EditorLog.Error($"dotnet завершился с кодом {process.ExitCode}. Подробности — в {logFile}");
            return new DotnetResult(success, errors, warnings, DateTime.Now - started);
        }
        catch (System.ComponentModel.Win32Exception)
        {
            EditorLog.Error("Не найден dotnet. Установи .NET 10 SDK (он ставится вместе с Visual Studio 2026) и перезапусти редактор.");
            return new DotnetResult(false, 1, 0, DateTime.Now - started);
        }
        catch (Exception exception)
        {
            EditorLog.Error("Не удалось запустить сборку: " + exception.Message);
            return new DotnetResult(false, 1, 0, DateTime.Now - started);
        }
    }
}
