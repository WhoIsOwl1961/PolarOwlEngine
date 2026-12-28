#nullable enable
using System.Collections;
using System.Reflection;
using System.Text.Json.Nodes;
using Engine;
using Engine.Scenes;
using Engine.Serialization;
using U = UnityEngine;

internal static class RegressionTests
{
    internal static void Run(Action<bool, string> check)
    {
        FixedStep(check);
        SaveRecovery(check);
        SceneHierarchy(check);
        TextureValidation(check);
        DestroyCallbacks(check);
        UnityLifecycle(check);
        CpuProfilerTests.Run(check);
        Lod3DTests.Run(check);
        ColdLoadProfileTests.Run(check);
    }

    private static void Expect<T>(Action action, Action<bool, string> check, string label) where T : Exception
    {
        try { action(); }
        catch (T) { check(true, label); return; }
        catch (TargetInvocationException e) when (e.InnerException is T) { check(true, label); return; }
        check(false, label);
    }

    private sealed class HeadlessGame(GameConfig config) : Game(config)
    {
        public int Steps;
        public int Frames;
        protected override void FixedUpdate(float dt) => Steps++;
        protected override void Update(float dt) => Frames++;
    }

    private static void FixedStep(Action<bool, string> check)
    {
        foreach (double invalid in new[] { 0d, -0.01d, double.NaN, double.PositiveInfinity, double.NegativeInfinity, double.Epsilon })
            Expect<ArgumentOutOfRangeException>(() => _ = new GameConfig { FixedStep = invalid },
                check, $"invalid fixed step ({invalid})");
        Expect<ArgumentOutOfRangeException>(() => _ = new GameConfig { MaxFixedStepsPerFrame = 0 },
            check, "invalid fixed step limit");
        var game = new HeadlessGame(new GameConfig { FixedStep = .01, MaxFixedStepsPerFrame = 3 });
        object[] args = { 1.0, 0.0 };
        typeof(Game).GetMethod("AdvanceSimulation", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(game, args);
        check(game.Steps == 3 && game.Frames == 1, "long frame limits fixed steps but still updates");
        check((double)args[1] >= 0 && (double)args[1] < .01 && game.Time.Alpha >= 0 && game.Time.Alpha <= 1,
            "long frame drops excessive simulation debt");
    }

    private static SaveSystem NewSaveSystem(string name, string root) =>
        (SaveSystem)Activator.CreateInstance(typeof(SaveSystem), BindingFlags.Instance | BindingFlags.NonPublic,
            null, new object[] { name, root }, null)!;

    private static void SaveRecovery(Action<bool, string> check)
    {
        string root = Directory.CreateTempSubdirectory("owl-save-regression-").FullName;
        try
        {
            foreach (string segment in new[] { ".", "..", "studio/../escape", @"studio\..\escape" })
                Expect<ArgumentException>(() => NewSaveSystem(segment, root), check, $"unsafe save folder rejected: {segment}");
            var saves = NewSaveSystem("studio/game", root);
            string direct = Path.Combine(root, "studio", "game");
            check(Path.GetFullPath(saves.FolderPath) == Path.GetFullPath(direct), "explicit test save directory");
            const string slot = "slot";
            saves.Save(slot, new RegressionSavePayload { Value = 1 });
            saves.Save(slot, new RegressionSavePayload { Value = 2 });
            string primary = saves.GetPath(slot);
            check(saves.Load<RegressionSavePayload>(slot)?.Value == 2, "latest save");
            File.WriteAllText(primary, "broken");
            check(saves.Load<RegressionSavePayload>(slot)?.Value == 1, "fallback to backup");
            check(saves.Exists(slot), "fallback leaves usable slot");
            saves.Save(slot, new RegressionSavePayload { Value = 3 });
            File.WriteAllText(primary, "broken again");
            check(saves.Load<RegressionSavePayload>(slot)?.Value == 1, "valid backup preserved across recovery and next save");
            saves.Delete(slot);
            check(!saves.TryLoad<RegressionSavePayload>(slot, out _), "deleted slot cannot resurrect from backup");
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    private static void SceneHierarchy(Action<bool, string> check)
    {
        var scene = new Scene();
        var data = JsonNode.Parse("""
            {"format":1,"type":"scene","objects":[
              {"id":2,"parent":1,"name":"child","position":[3,4]},
              {"id":1,"name":"parent","position":[10,20]}
            ]}
            """u8)!.AsObject();
        SceneSerializer.LoadInto(scene, data);
        var child = scene.Find("child")!;
        var parent = scene.Find("parent")!;
        check(ReferenceEquals(child.Transform.Parent, parent.Transform), "child before parent in scene file");
        check(child.Transform.Position == new System.Numerics.Vector2(3, 4), "out-of-order child keeps local position");
        check(child.Transform.WorldPosition == new System.Numerics.Vector2(13, 24), "out-of-order child world position");

        var duplicate = JsonNode.Parse("""
            {"format":1,"type":"scene","objects":[
              {"id":42,"name":"a"}, {"id":42,"name":"b"}
            ]}
            """u8)!.AsObject();
        int before = scene.ObjectCount;
        Expect<InvalidDataException>(() => SceneSerializer.LoadInto(scene, duplicate), check, "duplicate scene ids rejected");
        check(scene.ObjectCount == before, "invalid scene does not create partial objects");
        var cycle = JsonNode.Parse("""
            {"format":1,"type":"scene","objects":[{"id":1,"parent":2},{"id":2,"parent":1}]}
            """u8)!.AsObject();
        Expect<InvalidDataException>(() => SceneSerializer.LoadInto(scene, cycle), check, "cyclic scene parent rejected");
        var missing = JsonNode.Parse("""
            {"format":1,"type":"scene","objects":[{"id":2,"parent":99}]}
            """u8)!.AsObject();
        Expect<InvalidDataException>(() => SceneSerializer.LoadInto(scene, missing), check, "missing scene parent rejected");
        check(scene.ObjectCount == before, "invalid hierarchy never leaves partial objects");
    }

    private static void TextureValidation(Action<bool, string> check)
    {
        Expect<ArgumentOutOfRangeException>(() => Engine.Graphics.Texture.FromPixels(Array.Empty<byte>(), 0, 1),
            check, "zero-size texture rejected before GPU operation");
        Expect<ArgumentOutOfRangeException>(() => Engine.Graphics.Texture.FromPixels(Array.Empty<byte>(), int.MaxValue, int.MaxValue),
            check, "overflowing texture rejected before GPU operation");
        Expect<ArgumentException>(() => Engine.Graphics.Texture.FromPixels(Array.Empty<byte>(), 1, 1),
            check, "insufficient RGBA data rejected before GPU operation");
        var count = typeof(Engine.Graphics.Texture).GetMethod("RgbaByteCount", BindingFlags.Static | BindingFlags.NonPublic)!;
        check((int)count.Invoke(null, new object[] { 4, 3 })! == 48, "valid RGBA byte count");
    }

    private static void CallPrivate(object target, Type owner, string method, params object[] args) =>
        owner.GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(target, args);

    private static void DestroyCallbacks(Action<bool, string> check)
    {
        foreach (string method in new[] { "FlushDestroyed", "UnloadInternal" })
        {
            var scene = new Scene();
            var obj = scene.CreateGameObject("destroy");
            var self = obj.AddComponent(new SelfRemovingProbe());
            var removed = obj.AddComponent(new CountingProbe());
            var survivor = obj.AddComponent(new CountingProbe());
            self.Other = removed;
            scene.Destroy(obj);
            CallPrivate(scene, typeof(Scene), method);
            check(self.Calls == 1, $"{method}: OnDestroy self-removal exactly once");
            check(removed.Calls == 1, $"{method}: removed sibling OnDestroy exactly once");
            check(survivor.Calls == 1, $"{method}: remaining sibling callback not skipped");
            check(scene.ObjectCount == 0, $"{method}: all destroyed objects removed");
        }
    }

    private static void UnityLifecycle(Action<bool, string> check)
    {
        var config = new GameConfig { SaveFolder = "regression-" + Guid.NewGuid().ToString("N") };
        typeof(GameConfig).GetProperty("IsEditorPlay", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)!
            .SetValue(config, true);
        var game = new HeadlessGame(config);
        string root = Path.GetFullPath(game.Saves.FolderPath);
        string temp = Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.GetTempPath())) + Path.DirectorySeparatorChar;
        check(root.StartsWith(temp, StringComparison.OrdinalIgnoreCase), "headless Unity test uses isolated temp profile");
        check(!Directory.Exists(root), "headless Unity test profile did not exist before test");
        try
        {
            U.UnityRuntime.Attach(game, typeof(RegressionTests).Assembly);
            game.LoadScene(new Scene());
            CallPrivate(game, typeof(Game), "ApplyPendingScene");
            var go = new U.GameObject("coroutines");
            var behavior = go.AddComponent<U.MonoBehaviour>();
            int inner = 0, outer = 0;
            IEnumerator Inner()
            {
                try { yield return null; }
                finally { inner++; }
            }
            IEnumerator Outer()
            {
                try { yield return Inner(); }
                finally { outer++; }
            }
            var coroutine = behavior.StartCoroutine(Outer());
            check(coroutine != null && inner == 0 && outer == 0, "nested coroutine active");
            behavior.StopCoroutine(coroutine);
            check(inner == 1 && outer == 1, "cancellation disposes nested coroutine enumerators");
            behavior.StopCoroutine(coroutine);
            check(inner == 1 && outer == 1, "repeated cancellation is idempotent");
            behavior.StartCoroutine(Outer());
            go.SetActive(false);
            check(inner == 2 && outer == 2, "deactivation disposes coroutine enumerators");

            var source = new U.GameObject("original");
            var child = new U.GameObject("child");
            child.transform.SetParent(source.transform, false);
            var component = source.AddComponent<CloneProbe>();
            component.Initialize(child);
            var clone = U.Object.Instantiate(source);
            var clonedComponent = clone.GetComponent<CloneProbe>();
            var clonedChild = clone.transform.GetChild(0).gameObject;
            check(!ReferenceEquals(clonedChild, child), "clone creates distinct child");
            check(ReferenceEquals(clonedComponent.Child, clonedChild), "clone remaps child reference");
            check(!ReferenceEquals(clonedComponent.Children, component.Children) &&
                ReferenceEquals(clonedComponent.Children[0], clonedChild), "clone remaps independent list");
            check(clonedComponent.PublicValue == 23 && clonedComponent.SerializedValue == 29,
                "clone copies public and SerializeField values");
            check(clonedComponent.RuntimeValue == 3 && clonedComponent.NonSerializedValue == 5,
                "clone does not copy transient state");
            check(clonedComponent.Callback == null, "clone does not copy runtime delegates");
        }
        finally
        {
            try { CallPrivate(game, typeof(Game), "UnloadScene"); }
            finally
            {
                U.UnityRuntime.Detach(game);
                if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
            }
        }
    }

    private sealed class CountingProbe : Engine.Scenes.Component
    {
        public int Calls { get; private set; }
        protected override void OnDestroy() => Calls++;
    }

    private sealed class SelfRemovingProbe : Engine.Scenes.Component
    {
        public Engine.Scenes.Component? Other;
        public int Calls { get; private set; }
        protected override void OnDestroy()
        {
            if (++Calls != 1) return; // Avoid stack overflow on old implementation; assertion catches re-entry.
            var owner = GameObject;
            owner.RemoveComponent(this);
            if (Other != null) owner.RemoveComponent(Other);
        }
    }
}

public sealed class RegressionSavePayload
{
    public int Value { get; set; }
}

public sealed class CloneProbe : U.MonoBehaviour
{
    public U.GameObject Child = null!;
    public List<U.GameObject> Children = new();
    public int PublicValue = 2;
    [U.SerializeField] private int _serializedValue = 7;
    private int _runtimeValue = 3;
    [NonSerialized] public int NonSerializedValue = 5;
    public Action? Callback;
    public int SerializedValue => _serializedValue;
    public int RuntimeValue => _runtimeValue;
    public void Initialize(U.GameObject child)
    {
        Child = child;
        Children.Add(child);
        PublicValue = 23;
        _serializedValue = 29;
        _runtimeValue = 31;
        NonSerializedValue = 37;
        Callback = () => { };
    }
}
