using System.Runtime.InteropServices;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace OwlEditor;

/* Никакого выполнения кода: Roslyn разбирает, переписывает и проверяет только исходники.
 * Подключаются лишь совместимые файлы, когда владелец явно доверяет проекту. */
internal static class UnityScriptMigration
{
    internal sealed record Source(string Relative, string Text, string Guid);
    internal sealed record Adapted(string Relative, string Code, string Guid, bool Compatible,
        string? ComponentType, IReadOnlyDictionary<string,string> Fields, IReadOnlyList<string> Diagnostics);
    private static readonly string[] UnsupportedCallbacks =
    [
        "OnEnable","OnDisable","OnApplicationPause","OnApplicationFocus","OnApplicationQuit","OnGUI",
        "OnValidate","Reset","OnDrawGizmos","OnDrawGizmosSelected","OnCollisionEnter","OnCollisionExit",
        "OnCollisionStay","OnCollisionEnter2D","OnCollisionExit2D","OnCollisionStay2D",
        "OnTriggerEnter","OnTriggerExit","OnTriggerStay","OnTriggerEnter2D","OnTriggerExit2D","OnTriggerStay2D",
        "OnMouseDown","OnMouseUp","OnMouseEnter","OnMouseExit","OnMouseDrag","OnMouseOver","OnMouseUpAsButton",
        "OnBecameVisible","OnBecameInvisible","OnAnimatorMove","OnAnimatorIK","OnPreRender","OnPostRender",
    ];
    private static readonly string[] SupportedCallbacks = ["Awake","Start","Update","FixedUpdate","LateUpdate","OnDestroy"];
    private static readonly CSharpParseOptions Parse = new(LanguageVersion.Latest);
    private static readonly CSharpCompilationOptions CompilationOptions = new(OutputKind.DynamicallyLinkedLibrary);
    private static IEnumerable<MetadataReference> RuntimeReferences()
    {
        string runtime=Path.GetFullPath(RuntimeEnvironment.GetRuntimeDirectory());
        string appRoot=Path.GetFullPath(AppContext.BaseDirectory);
        bool bundled=string.Equals(Path.TrimEndingDirectorySeparator(runtime),Path.TrimEndingDirectorySeparator(appRoot),StringComparison.OrdinalIgnoreCase);
        // У self-contained приложения каталог runtime совпадает с каталогом редактора.
        // TPA тогда также содержит Roslyn, UnityCompat и другие зависимости OwlEditor,
        // которые не входят в игровой .csproj. Разрешаем только DLL из runtime pack.
        HashSet<string>? runtimePack=bundled?BundledRuntimeAssemblies():null;
        if(runtimePack is { Count:0 }) throw new InvalidOperationException("Не найден список системных DLL self-contained .NET в .deps.json.");
        foreach(string assembly in ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")??"").Split(Path.PathSeparator,StringSplitOptions.RemoveEmptyEntries))
            if(assembly.StartsWith(runtime,StringComparison.OrdinalIgnoreCase)
                &&(runtimePack is null||runtimePack.Contains(Path.GetFileName(assembly))))
                yield return MetadataReference.CreateFromFile(assembly);
        yield return MetadataReference.CreateFromFile(typeof(Engine.Game).Assembly.Location);
    }

    private static HashSet<string> BundledRuntimeAssemblies()
    {
        var result=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string? entry=System.Reflection.Assembly.GetEntryAssembly()?.GetName().Name;
        var manifests=((string?)AppContext.GetData("APP_CONTEXT_DEPS_FILES")??"")
            .Split(Path.PathSeparator,StringSplitOptions.RemoveEmptyEntries).ToList();
        if(entry is not null)manifests.Add(Path.Combine(AppContext.BaseDirectory,entry+".deps.json"));
        foreach(string manifest in manifests.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if(!File.Exists(manifest))continue;
            using var json=System.Text.Json.JsonDocument.Parse(File.ReadAllText(manifest));
            if(!json.RootElement.TryGetProperty("targets"u8,out var targets))continue;
            foreach(var target in targets.EnumerateObject())
            foreach(var library in target.Value.EnumerateObject())
            {
                if(!library.Name.StartsWith("runtimepack.Microsoft.NETCore.App.Runtime.",StringComparison.OrdinalIgnoreCase)
                    &&!library.Name.StartsWith("Microsoft.NETCore.App.Runtime.",StringComparison.OrdinalIgnoreCase))continue;
                if(!library.Value.TryGetProperty("runtime"u8,out var assets))continue;
                foreach(var asset in assets.EnumerateObject())
                    if(asset.Name.EndsWith(".dll",StringComparison.OrdinalIgnoreCase))
                        result.Add(Path.GetFileName(asset.Name));
            }
        }
        return result;
    }

    internal static IReadOnlyList<Adapted> Adapt(IReadOnlyList<Source> sources)
    {
        if(sources.Count==0)return [];
        var references=RuntimeReferences().ToArray();
        var originalTrees=sources.Select(s=>CSharpSyntaxTree.ParseText(s.Text,Parse,s.Relative)).ToArray();
        // Этот контекст используется только для различения пространства UnityEngine и одноимённого пользовательского идентификатора.
        var original=CSharpCompilation.Create("OwlUnityAnalysis",originalTrees,
            references.Append(MetadataReference.CreateFromFile(typeof(UnityEngine.MonoBehaviour).Assembly.Location)),CompilationOptions);
        var trees=new SyntaxTree[sources.Count];
        var messages=sources.Select(_=>new List<string>()).ToArray();
        var excluded=new HashSet<int>();
        for(int i=0;i<sources.Count;i++)
        {
            var tree=originalTrees[i];
            var rewritten=new NamespaceRewriter(original.GetSemanticModel(tree)).Visit(tree.GetRoot())!;
            trees[i]=CSharpSyntaxTree.Create((CSharpSyntaxNode)rewritten,Parse,sources[i].Relative);
            if(sources[i].Relative.Split('/','\\').Contains("Editor",StringComparer.OrdinalIgnoreCase))
            {
                messages[i].Add("Файл из папки Unity Editor; не подключается.");
                excluded.Add(i);
            }
            // Скрипты в условных ветвях сохраняются без изменений; символы UNITY_* в Polar Owl не определены.
            if(rewritten.DescendantTrivia(descendIntoTrivia:true).Any(t=>t.IsKind(SyntaxKind.IfDirectiveTrivia)&&t.ToString().Contains("UNITY_",StringComparison.Ordinal)))
                messages[i].Add("Есть условные ветви UNITY_*; проверь выбор платформы вручную.");
        }

        // Импортируемый проект использует обычные implicit usings SDK. Проверяем тот же набор.
        var implicitUsings=CSharpSyntaxTree.ParseText("""
            global using System;
            global using System.Collections.Generic;
            global using System.IO;
            global using System.Linq;
            global using System.Net.Http;
            global using System.Threading;
            global using System.Threading.Tasks;
            """,Parse,"<implicit-usings>");
        CSharpCompilation Make()=>CSharpCompilation.Create("OwlAdaptedUnity",
            trees.Where((_,i)=>!excluded.Contains(i)).Append(implicitUsings),references,CompilationOptions);
        var byTree=trees.Select((t,i)=>(t,i)).ToDictionary(x=>x.t,x=>x.i);
        // Пакетно исключаем некомпилируемые файлы, повторно проверяя зависимости оставшихся.
        CSharpCompilation final;
        while(true)
        {
            final=Make();
            var newlyExcluded=new HashSet<int>();
            foreach(var diagnostic in final.GetDiagnostics().Where(d=>d.Severity==DiagnosticSeverity.Error))
            {
                if(diagnostic.Location.SourceTree is not { } tree || !byTree.TryGetValue(tree,out int i))
                {
                    foreach(int j in Enumerable.Range(0,sources.Count).Where(j=>!excluded.Contains(j)))
                    {messages[j].Add("Общая ошибка компиляции: "+diagnostic);newlyExcluded.Add(j);}
                    continue;
                }
                messages[i].Add($"{diagnostic.Id} (строка {diagnostic.Location.GetLineSpan().StartLinePosition.Line+1}): {diagnostic.GetMessage()}");
                newlyExcluded.Add(i);
            }
            // Не оставляем Unity callbacks, у которых нет точного аналога в узком нативном слое.
            foreach(int i in Enumerable.Range(0,sources.Count).Where(i=>!excluded.Contains(i)&&!newlyExcluded.Contains(i)))
            {
                var semantic=final.GetSemanticModel(trees[i]);
                foreach(var c in trees[i].GetRoot().DescendantNodes().OfType<ClassDeclarationSyntax>())
                {
                    if(semantic.GetDeclaredSymbol(c) is not INamedTypeSymbol symbol||!IsBehaviour(symbol))continue;
                    foreach(var callback in c.Members.OfType<MethodDeclarationSyntax>())
                    {
                        string name=callback.Identifier.ValueText;
                        if(UnsupportedCallbacks.Contains(name)|| (SupportedCallbacks.Contains(name)&&
                            (callback.Modifiers.Any(SyntaxKind.StaticKeyword)||callback.Modifiers.Any(SyntaxKind.AsyncKeyword)
                             ||callback.ParameterList.Parameters.Count!=0||callback.TypeParameterList is not null
                             ||semantic.GetDeclaredSymbol(callback)?.ReturnsVoid!=true)))
                        {
                            messages[i].Add($"Метод {name} (строка {callback.GetLocation().GetLineSpan().StartLinePosition.Line+1}) не поддерживается нативным 2D-слоем.");
                            newlyExcluded.Add(i);
                        }
                    }
                }
                foreach(var call in trees[i].GetRoot().DescendantNodes().OfType<InvocationExpressionSyntax>())
                {
                    if(semantic.GetSymbolInfo(call).Symbol is not IMethodSymbol method||method.ContainingType.ToDisplayString()!="Engine.UnityMigration.Input"
                        ||call.ArgumentList.Arguments.Count==0)continue;
                    if(method.Name is not("GetAxis" or "GetAxisRaw" or "GetButton" or "GetButtonDown"))continue;
                    var constant=semantic.GetConstantValue(call.ArgumentList.Arguments[0].Expression);
                    bool supported=constant.HasValue&&constant.Value is string text&&
                        (method.Name.StartsWith("GetAxis",StringComparison.Ordinal)?text is "Horizontal" or "Vertical":text=="Jump");
                    if(!supported){messages[i].Add($"Нестандартная ось/кнопка Unity (строка {call.GetLocation().GetLineSpan().StartLinePosition.Line+1}); настрой ввод вручную.");newlyExcluded.Add(i);}
                }
            }
            newlyExcluded.ExceptWith(excluded);
            if(newlyExcluded.Count==0)break;
            excluded.UnionWith(newlyExcluded);
        }

        var adapted=new List<Adapted>();
        for(int i=0;i<sources.Count;i++)
        {
            var fields=new Dictionary<string,string>(StringComparer.Ordinal);
            string? type=null;
            bool compatible=!excluded.Contains(i);
            if(compatible)
            {
                var semantic=final.GetSemanticModel(trees[i]);
                var candidates=trees[i].GetRoot().DescendantNodes().OfType<ClassDeclarationSyntax>()
                    .Select(c=>semantic.GetDeclaredSymbol(c)).OfType<INamedTypeSymbol>()
                    .Where(c=>IsBehaviour(c)&&!c.IsAbstract&&c.ContainingType is null&&c.TypeParameters.Length==0
                        &&c.DeclaredAccessibility==Accessibility.Public
                        &&c.InstanceConstructors.Any(m=>m.Parameters.Length==0&&m.DeclaredAccessibility==Accessibility.Public)
                        &&c.Name==Path.GetFileNameWithoutExtension(sources[i].Relative)).Distinct(SymbolEqualityComparer.Default).ToArray();
                if(candidates.Length==1&&candidates[0] is INamedTypeSymbol component)
                {
                    type=component.ToDisplayString();
                    for(INamedTypeSymbol? t=component;t is not null&&t.ToDisplayString()!="Engine.UnityMigration.MonoBehaviour";t=t.BaseType)
                    {
                        foreach(var field in t.GetMembers().OfType<IFieldSymbol>().Where(f=>!f.IsStatic&&!f.IsReadOnly&&!f.IsConst&&!f.IsImplicitlyDeclared
                            &&!f.GetAttributes().Any(a=>a.AttributeClass?.ToDisplayString()=="System.NonSerializedAttribute")
                            &&(f.DeclaredAccessibility==Accessibility.Public||f.GetAttributes().Any(a=>a.AttributeClass?.ToDisplayString()=="Engine.UnityMigration.SerializeField"))))
                        {
                            string fieldType=field.Type.ToDisplayString();
                            if(fieldType is "int" or "float" or "double" or "bool" or "string" or "Engine.UnityMigration.Vector2" or "Engine.UnityMigration.Vector3")
                                fields.TryAdd(field.Name,fieldType);
                            else messages[i].Add($"Поле {field.Name} ({fieldType}) требует ручной сериализации.");
                        }
                    }
                }
                else if(trees[i].GetRoot().DescendantNodes().OfType<ClassDeclarationSyntax>()
                    .Any(c=>semantic.GetDeclaredSymbol(c) is INamedTypeSymbol t&&IsBehaviour(t)))
                    messages[i].Add("Код компилируется, но нет однозначного публичного компонента с именем файла; нужна ручная привязка.");
                messages[i].Add("Проверено компилятором для ограниченного нативного API; поведение требует игрового теста.");
            }
            adapted.Add(new(sources[i].Relative,trees[i].GetRoot().ToFullString(),sources[i].Guid,compatible,type,fields,messages[i]));
        }
        return adapted;
    }

    private static bool IsBehaviour(INamedTypeSymbol symbol)
    {
        for(INamedTypeSymbol? b=symbol.BaseType;b is not null;b=b.BaseType)
            if(b.ToDisplayString()=="Engine.UnityMigration.MonoBehaviour")return true;
        return false;
    }

    private sealed class NamespaceRewriter(SemanticModel model) : CSharpSyntaxRewriter
    {
        private bool IsUnity(SyntaxNode node)=>model.GetSymbolInfo(node).Symbol is INamespaceSymbol ns&&ns.ToDisplayString()=="UnityEngine";
        public override SyntaxNode? VisitIdentifierName(IdentifierNameSyntax node)
        {
            if(node.Identifier.ValueText=="UnityEngine"&&node.Parent is not AliasQualifiedNameSyntax&&IsUnity(node))
                return SyntaxFactory.ParseName("Engine.UnityMigration").WithTriviaFrom(node);
            return base.VisitIdentifierName(node);
        }
        public override SyntaxNode? VisitAliasQualifiedName(AliasQualifiedNameSyntax node)
        {
            if(node.Alias.Identifier.ValueText=="global"&&node.Name.Identifier.ValueText=="UnityEngine"&&IsUnity(node))
                return SyntaxFactory.ParseName("global::Engine.UnityMigration").WithTriviaFrom(node);
            return base.VisitAliasQualifiedName(node);
        }
    }
}
