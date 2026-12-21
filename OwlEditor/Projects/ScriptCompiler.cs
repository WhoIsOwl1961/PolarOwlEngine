using System.Reflection;
using System.Runtime.Loader;

namespace OwlEditor;

/// <summary>
/// Скрипты проекта: сборка (dotnet build) и подгрузка готовой .dll в редактор.
/// Каждая новая версия грузится в свой выгружаемый контекст, поэтому скрипты можно менять
/// и пересобирать, не перезапуская редактор.
/// </summary>
internal sealed class ScriptCompiler
{
    private readonly string _projectDirectory;
    private readonly string _csproj;
    private readonly string _assemblyName;
    private ScriptLoadContext? _context;
    private Task<DotnetResult>? _build;

    public ScriptCompiler(string projectDirectory, string csproj, string assemblyName)
    {
        _projectDirectory = projectDirectory;
        _csproj = csproj;
        _assemblyName = assemblyName;
    }

    /// <summary>Сейчас идёт сборка.</summary>
    public bool IsBuilding => _build is { IsCompleted: false };

    /// <summary>Подгруженная сборка со скриптами или null.</summary>
    public Assembly? Assembly { get; private set; }

    /// <summary>Последняя сборка была с ошибками.</summary>
    public bool HasErrors { get; private set; }

    /// <summary>Хотя бы одна сборка завершилась (удачно или нет).</summary>
    public bool FinishedOnce { get; private set; }

    /// <summary>Где dotnet build оставляет .dll проекта.</summary>
    public string OutputDll => Path.Combine(_projectDirectory, "bin", "Debug", "net10.0", _assemblyName + ".dll");

    /// <summary>Начать сборку в фоне. Результат — через Poll().</summary>
    public void StartBuild()
    {
        if (IsBuilding)
            return;
        EditorLog.Info("Компиляция скриптов…");
        string log = Path.Combine(_projectDirectory, "obj", "owl-build.log");
        _build = DotnetRunner.RunAsync(["build", _csproj, "-c", "Debug", "-v:minimal"], _projectDirectory, log);
    }

    /// <summary>
    /// Проверить фоновую сборку. true — сборка только что закончилась и новая .dll подгружена
    /// (сцену пора перезагрузить, чтобы компоненты стали новыми).
    /// </summary>
    public bool Poll(out bool finished)
    {
        finished = false;
        if (_build is null || !_build.IsCompleted)
            return false;
        var task = _build;
        _build = null;
        finished = true;
        FinishedOnce = true;

        DotnetResult result;
        try
        {
            result = task.Result;
        }
        catch (Exception exception)
        {
            EditorLog.Error("Сборка скриптов упала: " + exception.Message);
            HasErrors = true;
            return LoadFallback();
        }

        HasErrors = !result.Success;
        if (!result.Success)
        {
            EditorLog.Error($"Скрипты не скомпилировались: ошибок {result.ErrorCount}. Исправь их — редактор пересоберёт сам, когда сохранишь файл.");
            return LoadFallback();
        }
        string warnings = result.WarningCount > 0 ? $", предупреждений {result.WarningCount}" : "";
        EditorLog.Info($"Скрипты скомпилированы за {result.Duration.TotalSeconds:0.0} с{warnings}.");
        return Load(OutputDll);
    }

    /// <summary>Сборка не удалась, а скриптов ещё нет — берём .dll от прошлой удачной сборки, если она есть.</summary>
    private bool LoadFallback()
    {
        if (Assembly is not null || !File.Exists(OutputDll))
            return false;
        EditorLog.Warning("Подгружаю скрипты от прошлой удачной сборки.");
        return Load(OutputDll);
    }

    private bool Load(string dllPath)
    {
        if (!File.Exists(dllPath))
        {
            EditorLog.Error($"Не найдена собранная библиотека скриптов: {dllPath}");
            return false;
        }
        try
        {
            var previous = _context;
            var context = new ScriptLoadContext(dllPath);
            var assembly = context.LoadMain(dllPath);
            _context = context;
            Assembly = assembly;
            Engine.Serialization.ComponentRegistry.SetScriptAssembly(assembly);
            previous?.Unload(); // старые типы уйдут, когда на них не останется ссылок
            return true;
        }
        catch (Exception exception)
        {
            EditorLog.Error("Не удалось подгрузить скрипты: " + exception.Message);
            return false;
        }
    }

    /// <summary>Отпустить скрипты (проект закрывается).</summary>
    public void Unload()
    {
        Engine.Serialization.ComponentRegistry.SetScriptAssembly(null);
        Assembly = null;
        _context?.Unload();
        _context = null;
    }

    /// <summary>
    /// Отдельный контекст загрузки для скриптов. Движок, BRUTAL и всё, что уже загружено
    /// в редактор, — общие (иначе Component из скриптов и Component редактора были бы разными типами).
    /// Файлы читаются в память, поэтому .dll не блокируется и следующая сборка может её перезаписать.
    /// </summary>
    private sealed class ScriptLoadContext : AssemblyLoadContext
    {
        private readonly AssemblyDependencyResolver _resolver;

        public ScriptLoadContext(string mainPath)
            : base("OwlScripts", isCollectible: true)
        {
            _resolver = new AssemblyDependencyResolver(mainPath);
        }

        public Assembly LoadMain(string path) => LoadFromBytes(path);

        protected override Assembly? Load(AssemblyName assemblyName)
        {
            string? name = assemblyName.Name;
            if (name is null || name == "Engine" || name == "Engine.UnityCompat" || name.StartsWith("Brutal", StringComparison.Ordinal))
                return null;
            foreach (var loaded in Default.Assemblies)
            {
                if (string.Equals(loaded.GetName().Name, name, StringComparison.Ordinal))
                    return null; // уже есть у редактора — берём его
            }
            string? path = _resolver.ResolveAssemblyToPath(assemblyName);
            return path is null ? null : LoadFromBytes(path);
        }

        protected override nint LoadUnmanagedDll(string unmanagedDllName)
        {
            string? path = _resolver.ResolveUnmanagedDllToPath(unmanagedDllName);
            return path is null ? 0 : LoadUnmanagedDllFromPath(path);
        }

        private Assembly LoadFromBytes(string path)
        {
            using var dll = new MemoryStream(File.ReadAllBytes(path));
            string pdbPath = Path.ChangeExtension(path, ".pdb");
            if (!File.Exists(pdbPath))
                return LoadFromStream(dll);
            using var pdb = new MemoryStream(File.ReadAllBytes(pdbPath));
            return LoadFromStream(dll, pdb); // с .pdb в ошибках будут номера строк
        }
    }
}
