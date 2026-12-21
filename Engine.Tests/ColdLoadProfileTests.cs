#nullable enable
using System.Reflection;
using Engine;
using Engine.Serialization;

internal static class ColdLoadProfileTests
{
    internal static void Run(Action<bool, string> check)
    {
        var root = Path.Combine(Path.GetTempPath(), "NightOwl-load-tests-" + Guid.NewGuid().ToString("N"));
        var file = Path.Combine(root, "profile.scene");
        Directory.CreateDirectory(root);
        var config = new GameConfig { SaveFolder = "load-regression-" + Guid.NewGuid().ToString("N") };
        typeof(GameConfig).GetProperty(nameof(GameConfig.IsEditorPlay))!.SetValue(config, true);
        var game = new TestGame(config);
        var methods = BindingFlags.Instance | BindingFlags.NonPublic;
        try
        {
            File.WriteAllText(file, """{"objects":[{"id":1,"name":"Cold load test"}]}""");
            game.Content.RootDirectory = root;
            game.LoadScene(new FileScene("profile.scene"));
            CpuProfiler.BeginFrame();
            typeof(Game).GetMethod("ApplyPendingScene", methods)!.Invoke(game, null);
            object cached = game.Content.GetOrCreate("probe", () => new object());
            object again = game.Content.GetOrCreate<object>("probe", () => throw new Exception("Cache missed twice."));
            object? resolved = game.Content.ResolveAsset("probe");
            var snapshot = CpuProfiler.EndFrame()!;

            check(game.Scene?.Find("Cold load test") != null, "native file scene activated normally");
            check(snapshot.Entries.Any(e => e.Name == "Scene.File.Read") &&
                  snapshot.Entries.Any(e => e.Name == "Scene.File.Parse") &&
                  snapshot.Entries.Any(e => e.Name == "Scene.ValidateObjects") &&
                  snapshot.Entries.Any(e => e.Name == "Scene.InstantiateObjects") &&
                  snapshot.Entries.Any(e => e.Name == "Scene.Activate") &&
                  snapshot.Entries.Any(e => e.Name == "Scene.NotifyLoaded"),
                  "existing recorder captures native loading phases");
            check(ReferenceEquals(cached, again) && ReferenceEquals(cached, resolved) &&
                 snapshot.Entries.Single(e => e.Name == "Asset.CacheMiss.Other").Calls == 1 &&
                 snapshot.Entries.Single(e => e.Name == "Asset.Resolve").Calls == 1,
                 "asset hit does not contribute to creation time");
            check(snapshot.UnclosedScopes == 0, "load scopes close within the frame");
        }
        finally
        {
            CpuProfiler.CancelFrame();
            typeof(Game).GetMethod("UnloadScene", methods)!.Invoke(game, null);
            game.Content.Dispose();
            File.Delete(file);
            Directory.Delete(root);
        }
    }

    private sealed class TestGame(GameConfig config) : Game(config);
}
