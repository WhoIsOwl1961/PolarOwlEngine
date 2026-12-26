using Engine.Scenes;
using Engine.Serialization;
using UnityEngine;
using System.Text.Json.Nodes;

static void Check(bool success, string label)
{
    if (!success) throw new Exception(label);
    Console.WriteLine("PASS " + label);
}
Check(System.Text.Json.JsonSerializer.Deserialize<Engine.Project.ProjectSettings>("{}"u8)!.ScriptLanguage == "C#",
    "Legacy projects without a script language use C#");
foreach (var rotation in new[] { System.Numerics.Quaternion.Identity, System.Numerics.Quaternion.CreateFromYawPitchRoll(.4f, .8f, -.3f) })
{
    var matrixTestTransform = new Engine.Graphics.Transform3D { Position = new(-5, 2, 7), Rotation = rotation, Scale = new(-2, .5f, 4) };
    var expectedMatrix = System.Numerics.Matrix4x4.CreateScale(matrixTestTransform.Scale) *
        System.Numerics.Matrix4x4.CreateFromQuaternion(System.Numerics.Quaternion.Normalize(rotation)) *
        System.Numerics.Matrix4x4.CreateTranslation(matrixTestTransform.Position);
    Check(matrixTestTransform.Matrix == expectedMatrix, "3D transform with negative scale and rotation " + rotation);
}
var camera = new Engine.Graphics.Camera3D
{
    Position = System.Numerics.Vector3.Zero, Target = -System.Numerics.Vector3.UnitZ,
    Near = 1, Far = 20
};
foreach (bool ortho in new[] { false, true })
{
    camera.Orthographic = ortho;
    var matrix = camera.ViewProjection(16f/9);
    float Depth(float z)
    {
        var clip = System.Numerics.Vector4.Transform(new System.Numerics.Vector4(0,0,-z,1), matrix);
        return clip.Z / clip.W;
    }
    Check(Math.Abs(Depth(1)+1) < .0001f && Math.Abs(Depth(20)-1) < .0001f, $"GL clip depth ortho={ortho}");
}
Check(Engine.Graphics.Mesh3D.Cube.TriangleCount == 12 && Engine.Graphics.Mesh3D.Plane.TriangleCount == 2 &&
      Engine.Graphics.Mesh3D.Sphere(8,4).TriangleCount == 48, "primitive topology");
var transform3D = new Engine.Graphics.Transform3D { Position = new(1,2,3), Scale = new(2,2,2) };
Check(System.Numerics.Vector3.Transform(System.Numerics.Vector3.One, transform3D.Matrix) == new System.Numerics.Vector3(3,4,5), "3D transform order");

var scene = new Scene();
var item = scene.CreateGameObject("original");
var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".scene");
try
{
    SceneSerializer.Save(scene, path);
    item.Name = "changed";
    SceneSerializer.Save(scene, path);
    Check(File.ReadAllText(path + ".bak").Contains("original"), "backup");
    var copy = new Scene();
    SceneSerializer.LoadInto(copy, JsonNode.Parse(File.ReadAllText(path)).AsObject());
    Check(copy.Find("changed") != null, "scene round trip");
}
finally
{
    File.Delete(path);
    File.Delete(path + ".bak");
}
var data = SceneSerializer.SaveScene(scene);
data["objects"][0]["components"] = new JsonArray(new JsonObject { ["type"] = nameof(Broken), ["payload"] = 42 });
Check(ComponentRegistry.FindType(nameof(Broken)) == typeof(Broken), "constructor test registered");
var restored = new Scene();
SceneSerializer.LoadInto(restored, data);
Check(SceneSerializer.SaveScene(restored)["objects"][0]["components"][0]["payload"].GetValue<int>() == 42, "failed constructor preserves data");
item.AddComponent<Probe>();
scene.Destroy(item);
typeof(Scene).GetMethod("UnloadInternal", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).Invoke(scene, null);
Check(Probe.Count == 1, "queued destroy exactly once");

var mat = new Material();
mat.SetFloat("light", 2);
var clone = new Material(mat);
mat.SetFloat("light", 3);
Check(clone.GetFloat("light") == 2 && mat.GetFloat("light") == 3, "material copy");
var controller = new AnimatorController();
var idle = controller.AddState("Idle");
var clip = new AnimationClip();
clip.SetCurve("", typeof(Animator), "Blend", AnimationCurve.Linear(0, 0, 1, 1));
idle.motion = clip;
controller.stateMachine.defaultState = idle;
controller.AddState("Run");
var animator = new Animator { runtimeAnimatorController = controller };
animator.Update(0.25f);
Check(animator.IsParameterControlledByCurve("Blend") && Math.Abs(animator.GetFloat("Blend") - .25f) < .001f, "parameter curve");
animator.CrossFade("Run", .5f);
animator.Update(.25f);
Check(animator.IsInTransition(0) && animator.GetNextAnimatorStateInfo(0).IsName("Run"), "transition start");
animator.Update(.25f);
Check(!animator.IsInTransition(0) && animator.GetCurrentAnimatorStateInfo(0).IsName("Run"), "transition end");
var physics = new Scene();
physics.Physics.Gravity = new System.Numerics.Vector2(0, 310);
var roundtrip = new Scene();
SceneSerializer.LoadInto(roundtrip, SceneSerializer.SaveScene(physics));
Check(roundtrip.Physics.Gravity == physics.Physics.Gravity, "physics gravity round trip");
physics.Physics.Dispose();
roundtrip.Physics.Dispose();

static void ScriptContract()
{
    const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
    var game = new Engine.Project.ProjectGame(new Engine.Project.ProjectSettings());
    var scene = new Scene();
    var flat = scene.CreateGameObject("2D");
    var sprite = flat.AddComponent<Engine.Components.SpriteRenderer>();
    var a = flat.AddComponent<FrameProbe>();
    var solid = scene.CreateGameObject("3D");
    var model = solid.AddComponent<Model3D>();
    var b = solid.AddComponent<FrameProbe>();
    typeof(Scene).GetMethod("LoadInternal", flags)!.Invoke(scene, new object[]{game});
    void Step() => typeof(Scene).GetMethod("UpdateInternal", flags)!.Invoke(scene, new object[]{.5f});
    Step();
    Check(System.Runtime.InteropServices.Marshal.SizeOf<Engine.Project.ScriptFrame>() == 128, "script frame layout");
    Check(a.Last.First == 1 && a.Last.Id != b.Last.Id && a.Last.Is3D == 0 && b.Last.Is3D == 1, "unique script ids and dimensions");
    Check(flat.Transform.Position.X == 1 && Math.Abs(flat.Transform.Rotation - MathF.PI / 4) < .001f &&
        flat.Transform.Scale.Y == 2 && sprite.Color.A == .5f, "2D motion, scale, degrees and tint");
    Check(model.Position.Z == 2 && model.Rotation == new System.Numerics.Vector3(5,45,3) &&
        model.Scale.Y == 2 && model.Tint.A == .5f, "3D motion, scale, Euler rotation and tint");
    a.Enabled = false;
    Step();
    Check(a.State == 1 && b.State == 2 && b.Last.First == 0 && b.Last.State == 1, "disabled script and independent state");
    b.Remove = true;
    Step();
    Check(solid.IsDestroyed && !flat.IsDestroyed, "script destroy applies to owner only");
    typeof(Scene).GetMethod("UnloadInternal", flags)!.Invoke(scene, null);
}
ScriptContract();

RegressionTests.Run(Check);

public sealed class Broken : Engine.Scenes.Component
{
    public Broken() => throw new InvalidOperationException("expected test failure");
}
public sealed class Probe : Engine.Scenes.Component
{
    public static int Count;
    protected override void OnDestroy() => Count++;
}

public sealed class FrameProbe : Engine.Project.GameScript
{
    public Engine.Project.ScriptFrame Last;
    public bool Remove;
    protected override void Tick(ref Engine.Project.ScriptFrame f)
    {
        Last = f;
        f.State++;
        f.X += 2 * f.Dt;
        f.Z += 4 * f.Dt;
        f.Angle += f.Speed * f.Dt;
        f.Pitch = 5;
        f.Roll = 3;
        f.ScaleY = 2;
        f.Alpha = .5f;
        if (Remove) f.Destroy = 1;
    }
}
