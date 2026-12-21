using System.Text.Json.Nodes;
using Engine.Serialization;

namespace OwlEditor;

/// <summary>Шаблон нового проекта: стартовая сцена и скрипты.</summary>
internal sealed class ProjectTemplate
{
    public required string Id { get; init; }

    public required string Title { get; init; }

    public required string Description { get; init; }

    /// <summary>Стартовая сцена (JSON). Аргументы: пространство имён скриптов.</summary>
    public required Func<string, JsonObject> Scene { get; init; }

    /// <summary>Скрипты: имя файла → текст. Аргумент: пространство имён.</summary>
    public required Func<string, IReadOnlyDictionary<string, string>> Scripts { get; init; }
}

/// <summary>Шаблон нового проекта (режим вида меняется в редакторе).</summary>
internal static class ProjectTemplates
{
    public static IReadOnlyList<ProjectTemplate> All { get; } =
    [
        new ProjectTemplate
        {
            Id = "empty",
            Title = "2D",
            Description = "Пустая сцена и пример скрипта. Дальше всё — в редакторе.",
            Scene = _ => EmptyScene("#1B1F2AFF"),
            Scripts = ns => new Dictionary<string, string> { ["Rotator.cs"] = RotatorScript(ns) },
        },
        new ProjectTemplate
        {
            Id = "3d", Title = "3D", Description = "Куб, площадка и камера. В Play куб вращается.",
            Scene = ns =>
            {
                var scene = new Engine.Scenes.Scene();
                scene.CreateGameObject("Camera").AddComponent<Engine.Scenes.SceneCamera3D>();
                var floor = scene.CreateGameObject("Ground").AddComponent<Engine.Scenes.Model3D>();
                floor.Shape = Engine.Scenes.Primitive3D.Plane;
                floor.Scale = new(8,1,8);
                floor.Tint = new(.22f,.28f,.4f);
                var cube = scene.CreateGameObject("Cube").AddComponent<Engine.Scenes.Model3D>();
                cube.Position = new(0,.75f,0);
                cube.Scale = new(1.5f);
                var data = SceneSerializer.SaveScene(scene);
                data["objects"]![2]!["components"]!.AsArray().Add(new JsonObject { ["type"] = ns + ".Spin3D" });
                return data;
            },
            Scripts = ns => new Dictionary<string,string> { ["Spin3D.cs"] = $$"""
                using Engine.Scenes;
                namespace {{ns}};
                public sealed class Spin3D : Component
                {
                    public float Speed { get; set; } = 45;
                    protected override void Update(float dt)
                    {
                        if (GetComponent<Model3D>() is { } model)
                            model.Rotation += System.Numerics.Vector3.UnitY * Speed * dt;
                    }
                }
                """ }
        },
        MobileTemplates.Create(false),
        MobileTemplates.Create(true),
    ];

    // ---------- Сцены ----------

    private static JsonObject EmptyScene(string clearColor) => new()
    {
        ["format"] = SceneSerializer.FormatVersion,
        ["type"] = "scene",
        ["camera"] = new JsonObject { ["position"] = new JsonArray(0, 0), ["zoom"] = 1, ["rotation"] = 0 },
        ["clearColor"] = clearColor,
        ["objects"] = new JsonArray(),
    };

    // ---------- Скрипты ----------

    private static string RotatorScript(string ns) => $$"""
        using Engine.Scenes;

        namespace {{ns}};

        /// <summary>
        /// Пример скрипта: крутит объект. Повесь его на любой объект в редакторе
        /// (Инспектор → «Добавить компонент» → Rotator) и нажми «Играть».
        /// Публичные свойства с get и set видны в инспекторе и сохраняются в сцене.
        /// </summary>
        public sealed class Rotator : Component
        {
            /// <summary>Скорость вращения, градусов в секунду.</summary>
            public float DegreesPerSecond { get; set; } = 90f;

            protected override void Update(float dt)
            {
                Transform.Rotation += DegreesPerSecond * MathF.PI / 180f * dt;
            }
        }

        """;
}
