using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using Engine.Project;

namespace OwlEditor;

// Entry point for OwlScripts.targets. Each source file represents one scene component.
internal static class ScriptBuilder
{
    internal static int Run(string output)
    {
        try
        {
            var settings = ProjectSettings.Load(ProjectSettings.FileName);
            var language = ScriptLanguage.Find(settings.ScriptLanguage);
            if (language == ScriptLanguage.Default)
                throw new InvalidDataException("Проверьте scriptLanguage в project.owl.");
            string project = ProjectFiles.FindCsproj(Environment.CurrentDirectory)
                ?? throw new FileNotFoundException("Не найден проект игры.");
            string ns = ProjectFiles.GetAssemblyName(project);
            if (!Regex.IsMatch(ns, @"^[A-Za-z_][A-Za-z0-9_]*$"))
                throw new InvalidDataException("Недопустимое имя сборки: " + ns);

            string root = Directory.CreateDirectory(output).FullName;
            var bindings = new StringBuilder($"namespace @{ns};\n");
            var payload = new List<string>();
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var options = new EnumerationOptions
            {
                RecurseSubdirectories = true, IgnoreInaccessible = false,
                AttributesToSkip = FileAttributes.ReparsePoint
            };
            foreach (string source in Directory.EnumerateFiles("Scripts", "*" + language.Extension, options).Order())
            {
                string name = Path.GetFileNameWithoutExtension(source);
                if (!Regex.IsMatch(name, @"^[A-Za-z_][A-Za-z0-9_]*$") || !names.Add(name))
                    throw new InvalidDataException($"Имя компонента должно быть уникальным идентификатором: {source}");
                string folder = Directory.CreateDirectory(Path.Combine(root, name)).FullName;
                string[]? classes = language.Extension == ".java"
                    ? BuildJava(Path.GetFullPath(source), folder, name) : null;
                if (classes == null) Build(language, Path.GetFullPath(source), folder, name);
                string pattern = language.Extension switch
                {
                    ".go" or ".rs" or ".cpp" or ".c" => name + ".exe",
                    _ => name + language.Extension
                };
                var files = classes ?? Directory.GetFiles(folder, pattern);
                if (files.Length == 0) throw new InvalidDataException("Нет результата сборки " + source);
                payload.AddRange(files.Select(file => Path.GetRelativePath(root, file)));
                int speed = name == "Spin3D" ? 45 : 90;
                // Keep old projects on their per-instance text protocol without rewriting user code.
                string driver = ScriptLanguage.UsesFrameApi(File.ReadLines(source).FirstOrDefault())
                    ? "ExternalScript" : "ScriptProcess";
                bindings.AppendLine($$"""
                    public sealed class @{{name}} : global::Engine.Project.{{driver}}
                    {
                        public @{{name}}() : base("{{language.Extension}}") { Speed = {{speed}}f; }
                    }
                    """);
            }
            File.WriteAllText(Path.Combine(root, "Components.g.cs"), bindings.ToString());
            File.WriteAllLines(Path.Combine(root, "files.txt"), payload);
            return 0;
        }
        catch (Exception e)
        {
            Console.Error.WriteLine("PolarOwl : error OWL001: " + e.Message);
            return 1;
        }
    }

    private static string[] BuildJava(string file, string folder, string name)
    {
        // Включаем только файлы текущей компиляции, даже если изменились вложенные классы.
        var temp = Directory.CreateTempSubdirectory("owl-javac-");
        try
        {
            RunTool("javac", folder, "--release", "17", "-encoding", "UTF-8", "-d", temp.FullName, file);
            if (!File.Exists(Path.Combine(temp.FullName, name + ".class")))
                throw new InvalidDataException($"Ожидается класс {name} без package в {file}.");
            return temp.GetFiles("*.class").Select(item => item.CopyTo(Path.Combine(folder, item.Name), true).FullName).ToArray();
        }
        finally { temp.Delete(recursive: true); }
    }

    private static void Build(ScriptLanguage language, string file, string folder, string name)
    {
        string exe = Path.Combine(folder, name + ".exe");
        switch (language.Extension)
        {
            case ".py":
                RunTool("python", folder, "-I", "-c",
                    "import sys;compile(open(sys.argv[1],'rb').read(),sys.argv[1],'exec')", file);
                break;
            case ".lua":
                RunTool("lua", folder, "-E", "-e", "assert(loadfile(arg[1], 't'))", "-", file);
                break;
            case ".js":
                RunTool("node", folder, "--check", file);
                break;
            case ".ts":
                RunTool("node", folder, "--no-warnings", "-e",
                    "const code = require('node:module').stripTypeScriptTypes(require('fs').readFileSync(process.argv[1],'utf8'));" +
                    "new (require('node:vm').Script)(code, { filename: process.argv[1] });", file);
                break;
            case ".rs":
                RunTool("rustc", folder, "--edition=2021", "-C", "opt-level=2", "-o", exe, file);
                return;
            case ".go":
                RunTool("go", folder, "build", "-o", exe, file);
                return;
            case ".cpp":
            case ".c":
                bool cpp = language.Extension == ".cpp";
                string compiler = cpp ? "g++" : "gcc";
                try { ScriptTools.Resolve(compiler); }
                catch (FileNotFoundException) { compiler = "cl"; }
                if (compiler == "cl")
                    RunTool("cl", folder, "/nologo", "/utf-8", "/MT", "/O2", cpp ? "/std:c++17" : "/std:c17",
                        "/EHsc", "/Fe:" + exe, file);
                else
                    RunTool(compiler, folder, cpp ? "-std=c++17" : "-std=c17", "-O2", "-static", "-o", exe, file);
                return;
            default:
                throw new NotSupportedException(language.Name);
        }
        File.Copy(file, Path.Combine(folder, name + language.Extension), overwrite: true);
    }

    private static void ConfigureVisualStudio(ProcessStartInfo info)
    {
        string vs = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Microsoft Visual Studio");
        string kits = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Windows Kits", "10");
        if (!Directory.Exists(vs) || !Directory.Exists(Path.Combine(kits, "Include")))
            throw new FileNotFoundException("Установите инструменты Visual C++ и Windows SDK либо GCC.");
        var compiler = Directory.EnumerateDirectories(vs).OrderDescending()
            .SelectMany(Directory.EnumerateDirectories)
            .Select(path => Path.Combine(path, "VC", "Tools", "MSVC"))
            .Where(Directory.Exists).SelectMany(Directory.EnumerateDirectories).OrderDescending()
            .FirstOrDefault(path => File.Exists(Path.Combine(path, "bin", "Hostx64", "x64", "cl.exe")));
        var sdk = Directory.EnumerateDirectories(Path.Combine(kits, "Include")).OrderDescending()
            .FirstOrDefault(path => File.Exists(Path.Combine(path, "ucrt", "stdio.h")));
        if (compiler == null || sdk == null)
            throw new FileNotFoundException("Нужны Visual C++ x64 и Windows SDK либо GCC.");
        var lib = Path.Combine(kits, "Lib", Path.GetFileName(sdk));
        info.FileName = Path.Combine(compiler, "bin", "Hostx64", "x64", "cl.exe");
        info.Environment["INCLUDE"] = string.Join(";", Path.Combine(compiler, "include"),
            Path.Combine(sdk, "ucrt"), Path.Combine(sdk, "shared"), Path.Combine(sdk, "um"));
        info.Environment["LIB"] = string.Join(";", Path.Combine(compiler, "lib", "x64"),
            Path.Combine(lib, "ucrt", "x64"), Path.Combine(lib, "um", "x64"));
    }

    // Некоторые компиляторы Windows выводят пути и ошибки в локальной кодировке.
    // В MSBuild передаём UTF-8 даже для названий папок на кириллице.
    private static async Task<string> ReadDiagnostics(Stream stream, string tool)
    {
        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer).ConfigureAwait(false);
        var bytes = buffer.ToArray();
        try { return new UTF8Encoding(false, true).GetString(bytes); }
        catch (DecoderFallbackException) when (OperatingSystem.IsWindows())
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            var locale = System.Globalization.CultureInfo.CurrentCulture.TextInfo;
            return Encoding.GetEncoding(tool == "cl" ? locale.OEMCodePage : locale.ANSICodePage).GetString(bytes);
        }
        catch (DecoderFallbackException) { return Encoding.UTF8.GetString(bytes); }
    }

    private static void RunTool(string tool, string folder, params string[] arguments)
    {
        var info = new ProcessStartInfo()
        {
            UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = folder,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true
        };
        try { info.FileName = ScriptTools.Resolve(tool); }
        catch (FileNotFoundException) when (tool == "cl" && OperatingSystem.IsWindows())
        {
            ConfigureVisualStudio(info);
        }
        foreach (var argument in arguments) info.ArgumentList.Add(argument);
        using var process = Process.Start(info) ?? throw new IOException("Не удалось запустить " + tool);
        var output = ReadDiagnostics(process.StandardOutput.BaseStream, tool);
        var error = ReadDiagnostics(process.StandardError.BaseStream, tool);
        process.StandardInput.Close();
        if (!process.WaitForExit(120000))
        {
            process.Kill(true);
            throw new TimeoutException("Время сборки истекло: " + tool);
        }
        Console.Write(output.GetAwaiter().GetResult());
        Console.Error.Write(error.GetAwaiter().GetResult());
        if (process.ExitCode != 0) throw new InvalidDataException($"Ошибка {tool} при сборке {Path.GetFileName(folder)}.");
    }
}
