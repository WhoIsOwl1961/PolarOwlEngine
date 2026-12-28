using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;

namespace OwlEditor;

/* Небольшой реальный формат Unity YAML; тест не зависит от установленного Unity и не запускает игру. */
internal static class UnityMigrationTests
{
    internal static void Run(string root, Action<bool, string> check)
    {
        string source = Path.Combine(root, "UnityFixture");
        string target = Path.Combine(root, "Migrated");
        Directory.CreateDirectory(source);
        void Put(string path, string body)
        {
            string file = Path.Combine(source,path);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, body.ReplaceLineEndings("\r\n"), new UTF8Encoding(false));
        }
        Put("ProjectSettings/ProjectVersion.txt", "m_EditorVersion: 2022.3.20f1\n");
        Put("ProjectSettings/ProjectSettings.asset", "PlayerSettings:\n  productName: \"Пробная игра\"\n  companyName: Owl\n  defaultScreenWidth: 960\n  defaultScreenHeight: 540\n  resizableWindow: 0\n");
        Put("ProjectSettings/EditorBuildSettings.asset", "EditorBuildSettings:\n  m_Scenes:\n  - enabled: 0\n    path: Assets/Scenes/Alpha.unity\n  - enabled: 1\n    path: Assets/Scenes/Main.unity\n");
        Put("ProjectSettings/TagManager.asset", "TagManager:\n  m_SortingLayers:\n  - name: Default\n    uniqueID: 0\n    locked: 0\n  - name: Actors\n    uniqueID: 42\n    locked: 0\n");
        Put("Packages/manifest.json", "{\"dependencies\":{\"com.unity.inputsystem\":\"1.0\"}}");
        Put("Assets/Resources/player.png", "fixture bytes, not a decoded image");
        Put("Assets/Resources/player.png.meta", "fileFormatVersion: 2\nguid: 0123456789abcdef0123456789abcdef\nTextureImporter:\n  spriteMode: 1\n  spritePixelsToUnits: 50\n  alignment: 9\n  spritePivot: {x: 0.25, y: 0.75}\n  textureSettings:\n    filterMode: 0\n");
        Put("Assets/Scripts/Player.cs", """
            // UnityEngine in comments must remain.
            using UnityEngine;
            namespace Demo;
            public class Player : MonoBehaviour
            {
                public float speed = 3;
                [SerializeField] private bool run = true;
                public Vector2 offset;
                public string label = "UnityEngine";
                private void Update() { transform.position += Vector3.right * speed * Time.deltaTime; }
            }
            """);
        Put("Assets/Scripts/Unsupported.cs","using UnityEngine; public class Unsupported : MonoBehaviour { Rigidbody2D rb; }");
        Put("Assets/Scripts/Dependent.cs","public class Dependent { public Unsupported Script; }");
        Put("Assets/Scripts/Event.cs","using UnityEngine; public class Event : MonoBehaviour { void OnEnable() {} }");
        Put("Assets/Scripts/Player.cs.meta", "guid: abcdefabcdefabcdefabcdefabcdefab\n");
        Put("Assets/Editor/Tool.cs", "using UnityEditor;");
        Put("Assets/Sample.prefab", "not a converted prefab");
        Put("Assets/Prefabs/Thing.prefab", """
            %YAML 1.1
            --- !u!1 &1
            GameObject:
              m_Name: Thing
            --- !u!4 &10
            Transform:
              m_GameObject: {fileID: 1}
              m_Father: {fileID: 0}
            --- !u!1 &2
            GameObject:
              m_Name: Child
            --- !u!4 &20
            Transform:
              m_GameObject: {fileID: 2}
              m_LocalPosition: {x: 2, y: 1, z: 0}
              m_Father: {fileID: 10}
            --- !u!212 &21
            SpriteRenderer:
              m_GameObject: {fileID: 2}
              m_Sprite: {fileID: 21300000, guid: 0123456789abcdef0123456789abcdef, type: 3}
            --- !u!114 &22
            MonoBehaviour:
              m_GameObject: {fileID: 2}
              m_Script: {fileID: 11500000, guid: abcdefabcdefabcdefabcdefabcdefab, type: 3}
              speed: 5.5
              run: 0
              offset: {x: 2, y: 3}
              label: hello
            """);
        Put("Assets/Prefabs/Nested.prefab", """
            %YAML 1.1
            --- !u!1001 &1
            PrefabInstance:
              m_SourcePrefab: {fileID: 100100000, guid: abcdefabcdefabcdefabcdefabcdefab, type: 3}
            """);
        Put("Assets/Unsupported.ogg", "audio format not imported");
        Put("Assets/Scenes/Alpha.unity", "%YAML 1.1\n--- !u!1 &1\nGameObject:\n  m_Name: Other\n--- !u!4 &2\nTransform:\n  m_GameObject: {fileID: 1}\n  m_LocalPosition: {x: 0, y: 0, z: 0}\n  m_Father: {fileID: 0}\n");
        Put("Assets/Scenes/Main.unity", """
            %YAML 1.1
            %TAG !u! tag:unity3d.com,2011:
            --- !u!1 &1
            GameObject:
              m_Name: Parent
              m_TagString: Untagged
              m_IsActive: 1
            --- !u!4 &10
            Transform:
              m_GameObject: {fileID: 1}
              m_LocalPosition: {x: 2, y: 3, z: 0}
              m_LocalRotation: {x: 0, y: 0, z: 0.7071068, w: 0.7071068}
              m_LocalScale: {x: 1, y: 2, z: 1}
              m_Father: {fileID: 0}
            --- !u!1 &2
            GameObject:
              m_Name: "Player sprite"
              m_TagString: Player
              m_IsActive: 0
            --- !u!4 &20
            Transform:
              m_GameObject: {fileID: 2}
              m_LocalPosition: {x: 1, y: 2, z: 0}
              m_Father: {fileID: 10}
            --- !u!212 &21
            SpriteRenderer:
              m_GameObject: {fileID: 2}
              m_Enabled: 1
              m_Sprite: {fileID: 21300000, guid: 0123456789abcdef0123456789abcdef, type: 3}
              m_Color: {r: 1, g: 0.5, b: 0.25, a: 1}
              m_FlipX: 1
              m_SortingLayerID: 42
              m_SortingOrder: 5
            --- !u!114 &22
            MonoBehaviour:
              m_GameObject: {fileID: 2}
              m_Script: {fileID: 11500000, guid: abcdefabcdefabcdefabcdefabcdefab, type: 3}
              speed: 4.5
              run: 1
              offset: {x: 1, y: -2}
              label: scene
            --- !u!61 &23
            BoxCollider2D:
              m_GameObject: {fileID: 2}
            --- !u!1 &3
            GameObject:
              m_Name: Camera
              m_TagString: MainCamera
            --- !u!4 &30
            Transform:
              m_GameObject: {fileID: 3}
              m_LocalPosition: {x: 4, y: 5, z: -10}
              m_Father: {fileID: 0}
            --- !u!20 &31
            Camera:
              m_GameObject: {fileID: 3}
              m_Enabled: 1
              orthographic: 1
              orthographic size: 2.7
              m_BackGroundColor: {r: 0.1, g: 0.2, b: 0.3, a: 1}
            """);
        // Бинарная сцена оставляется исходником с предупреждением.
        Put("Assets/Scenes/Binary.unity", "unrecognized binary scene");
        Dictionary<string,string> Snapshot() => Directory.EnumerateFiles(source,"*",SearchOption.AllDirectories)
            .ToDictionary(f => Path.GetRelativePath(source,f),f => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(f))));
        var before = Snapshot();
        var info = UnityMigration.ReadInfo(source);
        check(info == new UnityMigration.ProjectInfo("Пробная игра","Owl",960,540), "Unity: настройки CRLF и имя/студия/разрешение");
        string Create(string staging, UnityMigration.ProjectInfo i)
        {
            string folder = Path.Combine(staging, "Imported");
            Directory.CreateDirectory(Path.Combine(folder, "Assets", "Scenes"));
            Directory.CreateDirectory(Path.Combine(folder, "Scripts"));
            File.WriteAllText(Path.Combine(folder,"Imported.csproj"),"<Project Sdk=\"Microsoft.NET.Sdk\"></Project>");
            File.WriteAllText(Path.Combine(folder,"project.owl"), $$"""{"Name":"Imported","Width":{{i.Width}},"Height":{{i.Height}},"StartScene":"Scenes/Main.scene"}""");
            File.WriteAllText(Path.Combine(folder,"Assets","Scenes","Main.scene"),"{}");
            File.WriteAllText(Path.Combine(folder,"Scripts","Rotator.cs"),"fixture demo");
            return folder;
        }

        var result = UnityMigration.Import(source,target,"Imported",info,Create);
        check(result.Scenes == 2 && result.Objects == 4 && result.Sprites == 1 && result.Scripts == 5 && result.Assets == 1 && result.Prefabs == 1 && result.AdaptedScripts == 1 && result.ConnectedScripts == 0, "Unity: счётчики импортированных объектов и форматов");
        string final = result.Folder;
        var settings = JsonNode.Parse(File.ReadAllText(Path.Combine(final,"project.owl")))!;
        check(settings["StartScene"]!.GetValue<string>() == "Scenes/Unity/Scenes/Main.scene" && !settings["Resizable"]!.GetValue<bool>(),
            "Unity: первый включённый Build Settings и параметры окна");
        var data = JsonNode.Parse(File.ReadAllText(Path.Combine(final,"Assets","Scenes","Unity","Scenes","Main.scene")))!;
        var objects = data["objects"]!.AsArray();
        var parent = objects[0]!;
        var child = objects[1]!;
        var visual = objects[3]!;
        var camera = data["camera"]!;
        check(parent["name"]!.GetValue<string>()=="Parent" && parent["position"]![0]!.GetValue<float>()==200 && parent["position"]![1]!.GetValue<float>()==-300
            && Math.Abs(parent["rotation"]!.GetValue<float>()+MathF.PI/2)<.0001f, "Unity: перевод осей, единиц, вращения");
        check(child["parent"]!.GetValue<int>()==parent["id"]!.GetValue<int>() && !child["active"]!.GetValue<bool>() && child["tag"]!.GetValue<string>()=="Player",
            "Unity: сохранение иерархии, тега и неактивного объекта");
        var component = visual["components"]![0]!;
        check(visual["parent"]!.GetValue<int>()==child["id"]!.GetValue<int>() && visual["scale"]![0]!.GetValue<float>()==2
            && component["Texture"]!.GetValue<string>()=="texture|Resources/player.png|True"
            && component["Color"]!.GetValue<string>()=="#FF8040FF"
            && component["Pivot"]![0]!.GetValue<float>()==.25f && component["Pivot"]![1]!.GetValue<float>()==.25f
            && component["Layer"]!.GetValue<int>()==1 && component["Order"]!.GetValue<int>()==5 && component["FlipX"]!.GetValue<bool>(),
            "Unity: GUID, PPU, pivot, цвет, отражение и порядок отрисовки");
        check(camera["position"]![0]!.GetValue<float>()==400 && camera["position"]![1]!.GetValue<float>()==-500
            && Math.Abs(camera["zoom"]!.GetValue<float>()-1)<.0001f && data["clearColor"]!.GetValue<string>()=="#1A334CFF",
            "Unity: ортографическая камера и цвет фона");
        check(File.Exists(Path.Combine(final,"UnitySource","Assets","Scripts","Player.cs")) && File.Exists(Path.Combine(final,"UnitySource","Assets","Editor","Tool.cs"))
            && !File.Exists(Path.Combine(final,"Scripts","Rotator.cs"))
            && File.ReadAllText(Path.Combine(final,"Imported.csproj")).Contains("Compile Remove=\"UnitySource\\**\\*.cs\""),
            "Unity: код сохраняется вне компиляции");
        string report = File.ReadAllText(result.Report);
        check(report.Contains("BoxCollider2D") && report.Contains("MonoBehaviour Scripts/Player.cs") && report.Contains("Unsupported.ogg") && report.Contains("Binary.unity")
            && report.Contains("Packages/manifest.json"), "Unity: отчёт по неподдерживаемым форматам и компонентам");
        string rewritten = File.ReadAllText(Path.Combine(final,"UnityAdapted","Assets","Scripts","Player.cs"));
        check(rewritten.Contains("using Engine.UnityMigration;") && rewritten.Contains("// UnityEngine in comments") && rewritten.Contains("\"UnityEngine\"")
            && !Directory.Exists(Path.Combine(final,"Scripts","UnityMigrated")) && report.Contains("Unsupported.cs") && report.Contains("Dependent.cs") && report.Contains("OnEnable"),
            "Unity: Roslyn сохраняет комментарии/строки, проверяет зависимости; доверие выключено");
        string trustedTarget = Path.Combine(root,"TrustedMigrated");
        var trusted=UnityMigration.Import(source,trustedTarget,"Imported",info,Create,trustScripts:true);
        check(trusted.AdaptedScripts==1 && trusted.ConnectedScripts==1
            && File.Exists(Path.Combine(trusted.Folder,"Scripts","UnityMigrated","Scripts","Player.cs"))
            && !File.Exists(Path.Combine(trusted.Folder,"Scripts","UnityMigrated","Scripts","Unsupported.cs")),
            "Unity: явное доверие подключает только прошедшие проверку исходники");
        var trustedScene=JsonNode.Parse(File.ReadAllText(Path.Combine(trusted.Folder,"Assets","Scenes","Unity","Scenes","Main.scene")))!;
        var scriptComponent=trustedScene["objects"]![1]!["components"]![0]!;
        check(scriptComponent["type"]!.GetValue<string>()=="Demo.Player" && scriptComponent["unityFields"]!["speed"]!.GetValue<float>()==4.5f
            && scriptComponent["unityFields"]!["run"]!.GetValue<bool>() && scriptComponent["unityFields"]!["offset"]![1]!.GetValue<float>()==-2,
            "Unity: MonoBehaviour привязан по GUID, поля сцены перенесены в нативный компонент");
        var prefab=JsonNode.Parse(File.ReadAllText(Path.Combine(trusted.Folder,"Assets","Prefabs","Unity","Prefabs","Thing.prefab")))!;
        check(prefab["type"]!.GetValue<string>()=="prefab" && prefab["objects"]!.AsArray().Count==3
            && prefab["objects"]![1]!["parent"]!.GetValue<int>()==1
            && prefab["objects"]![1]!["components"]![0]!["unityFields"]!["speed"]!.GetValue<float>()==5.5f
            && prefab["objects"]![2]!["components"]![0]!["Texture"]!.GetValue<string>()=="texture|Resources/player.png|True"
            && !File.Exists(Path.Combine(trusted.Folder,"Assets","Prefabs","Unity","Prefabs","Nested.prefab"))
            && File.ReadAllText(trusted.Report).Contains("вложенный префаб/вариант"), "Unity: нативный префаб, иерархия, спрайт и привязка скрипта; вложенный пропущен");
        check(before.OrderBy(kv=>kv.Key).SequenceEqual(Snapshot().OrderBy(kv=>kv.Key)), "Unity: исходные файлы побайтно не изменены");
        // Проверяем реальные native callback и преобразование координат без открытия окна и звукового устройства.
        var scene = new Engine.Scenes.Scene();
        var config = new Engine.GameConfig { SaveFolder = "UnityMigrationQA/" + Guid.NewGuid().ToString("N") };
        typeof(Engine.GameConfig).GetProperty("IsEditorPlay")!.SetValue(config,true);
        var game = new MigrationTestGame(config);
        game.Audio.Muted=true;
        game.Audio.MasterVolume=0;
        var flags=System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic;
        typeof(Engine.Scenes.Scene).GetMethod("LoadInternal",flags)!.Invoke(scene,[game]);
        try
        {
            scene.Camera.Zoom=1.5f; scene.Camera.Position=new(23,45);
            var obj=scene.CreateGameObject("Motion");
            obj.Transform.Position=new(200,-300);
            var motion=new MotionProbe();
            motion.LoadData(new JsonObject { ["unityFields"]=new JsonObject { ["speed"]=4.0, ["steps"]=2, ["run"]=true, ["offset"]=new JsonArray(1.0,2.0) } });
            obj.AddComponent(motion);
            typeof(Engine.Scenes.Scene).GetMethod("UpdateInternal",flags)!.Invoke(scene,[.5f]);
            check(Math.Abs(obj.Transform.WorldPosition.X-400)<.001f&&Math.Abs(obj.Transform.WorldPosition.Y+350)<.001f
                &&Math.Abs(obj.Transform.WorldRotation+MathF.PI/4)<.001f&&scene.Camera.Zoom==1.5f&&scene.Camera.Position==new System.Numerics.Vector2(23,45)
                &&motion.steps==3&&motion.offset.y==2,"Unity: нативные callback, поля, движение и вращение Y-up без смены камеры");
            var serialized=new JsonObject();motion.SaveData(serialized);
            check(serialized["unityFields"]!["steps"]!.GetValue<int>()==3&&serialized["unityFields"]!["speed"]!.GetValue<float>()==4,
                "Unity: изменённые поля сериализуются в нативную сцену");
        }
        finally { typeof(Engine.Scenes.Scene).GetMethod("UnloadInternal",flags)!.Invoke(scene,null); }
        var alias=UnityScriptMigration.Adapt([new("Alias.cs","using U=UnityEngine; public class Alias : U.MonoBehaviour { public global::UnityEngine.Vector2 v; }","")]).Single();
        check(alias.Compatible&&alias.Code.Contains("using U=Engine.UnityMigration")&&alias.Code.Contains("global::Engine.UnityMigration.Vector2"),
            "Unity: Roslyn адаптирует alias и полное имя пространства");
        var editorOnly=UnityScriptMigration.Adapt([new("RoslynOnly.cs","public class RoslynOnly { public string Parse()=>Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree.ParseText(\"class C{}\").ToString(); }","")]).Single();
        check(!editorOnly.Compatible,"Unity: зависимости самого редактора не считаются игровыми ни в SDK, ни в self-contained");
        bool existingBlocked=false, nestedBlocked=false, failureClean=false;
        try { UnityMigration.Import(source,target,"Imported",info,Create); } catch (IOException) { existingBlocked=true; }
        try { UnityMigration.Import(source,source,"Imported",info,Create); } catch (IOException) { nestedBlocked=true; }
        try { UnityMigration.Import(source,target,"Failed",info,(staging,i)=>throw new InvalidOperationException("test")); }
        catch (InvalidOperationException) { failureClean=!Directory.Exists(Path.Combine(target,"Failed")) && !Directory.EnumerateDirectories(target,".owl-migration-*").Any(); }
        check(existingBlocked && nestedBlocked && failureClean, "Unity: существующая/вложенная папка отклоняется, ошибка не оставляет проект");
    }
    private sealed class MigrationTestGame(Engine.GameConfig config):Engine.Game(config);
    public sealed class MotionProbe:Engine.UnityMigration.MonoBehaviour
    {
        public float speed=1;
        public int steps;
        [Engine.UnityMigration.SerializeField] private bool run=false;
        public Engine.UnityMigration.Vector2 offset=new(0,0);
        private void Update()
        {
            if(!run)return;
            transform.position+=Engine.UnityMigration.Vector3.right*speed*Time.deltaTime;
            transform.Translate(Engine.UnityMigration.Vector3.up*Time.deltaTime,Engine.UnityMigration.Space.World);
            transform.Rotate(0,0,90*Time.deltaTime);
            steps++;
        }
    }
}
