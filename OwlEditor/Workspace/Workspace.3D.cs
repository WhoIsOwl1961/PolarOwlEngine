using System.Numerics;
using Brutal.ImGuiApi;
using Engine.Graphics;
using Engine.Scenes;

namespace OwlEditor;

internal sealed partial class Workspace
{
    private bool _mode3D, _grid3D = true;
    private readonly Camera3D _eye = new() { Position = new(5,4,7) };
    private Vector3 Forward3D => Vector3.Normalize(_eye.Target-_eye.Position);
    private readonly List<MeshRenderer> _lines3D = Grid3D();
    private readonly List<Model3D> _pickModels = [];
    private static readonly Vector3[] Axes = [Vector3.UnitX,Vector3.UnitY,Vector3.UnitZ];
    private static readonly Color[] Colors3D = [new(1,.27f,.23f),new(.25f,1,.43f),new(.25f,.56f,1)];
    private static readonly string[] Labels3D = ["Сдвиг W","Вращение E","Размер R"];
    private int _tool3, _axis3 = -1;
    private Vector2 _start3, _direction3;
    private Vector3 _initial3;
    private float _pixels3;
    private Model3D? _drag3;

    private static List<MeshRenderer> Grid3D()
    {
        var grid = new Scene3D();
        for (int i = -20; i <= 20; i++)
        {
            var c = i%5 == 0 ? new Color(.42f,.44f,.5f) : new Color(.26f,.28f,.33f);
            grid.Add(Mesh3D.Cube,new(i,-.012f,0),new(.014f,.012f,40),i==0 ? Color.Blue : c);
            grid.Add(Mesh3D.Cube,new(0,-.012f,i),new(40,.012f,.014f),i==0 ? Color.Red : c);
        }
        return grid.Objects;
    }

    private void Add3D(Primitive3D shape)
    {
        _mode3D = true;
        float x = 0;
        if (ActiveScene != null && shape != Primitive3D.Plane)
        {
            _pickModels.Clear();
            ActiveScene.FindComponents(_pickModels);
            for (int n=1; _pickModels.Any(m => m.Shape != Primitive3D.Plane && Math.Abs(m.World.Translation.X-x)<.6f); n++)
                x = (n%2 == 1 ? 1 : -1)*((n+1)/2)*1.3f;
        }
        CreateObject(shape.ToString(), o =>
        {
            o.Transform.Position = Vector2.Zero;
            o.AddComponent(new Model3D {
                Shape = shape,
                Scale = shape == Primitive3D.Plane ? new(6,1,6) : Vector3.One,
                Position = Vector3.UnitX*x + Vector3.UnitY * (shape == Primitive3D.Plane ? 0 : shape == Primitive3D.Capsule ? 1 : .5f)
            });
        });
    }

    private void CameraFromView()
    {
        _mode3D = true;
        var camera = ActiveScene?.FindComponent<SceneCamera3D>();
        if (camera == null)
            CreateObject("Camera 3D", o => camera = o.AddComponent<SceneCamera3D>());
        if (camera == null) return;
        Selected = camera.GameObject;
        camera.Position = _eye.Position;
        camera.Target = _eye.Target;
        camera.Orthographic = _eye.Orthographic;
        camera.Height = _eye.Height;
        CommitUndo();
    }

    private void Tools3D()
    {
        if (ImGui.SmallButton("+ 3D"u8)) ImGui.OpenPopup("shapes3d"u8);
        if (ImGui.BeginPopup("shapes3d"u8))
        {
            foreach (var shape in Enum.GetValues<Primitive3D>())
                if (ImGui.MenuItem(shape.ToString())) Defer(() => Add3D(shape));
            ImGui.EndPopup();
        }
        ImGui.SameLine();
        for (int i = 0; i < 3; i++)
        {
            if (ToolButton(Labels3D[i], _tool3 == i)) _tool3 = i;
            ImGui.SameLine();
        }
        ImGui.Checkbox("Сетка"u8, ref _grid3D);
        ImGui.SameLine();
        if (ToolButton("Орто", _eye.Orthographic)) _eye.Orthographic ^= true;
        ImGui.SameLine();
        if (ImGui.SmallButton("Вид → камера"u8)) Defer(CameraFromView);
        Gui.Tooltip("Сохранить текущий ракурс для игры. ПКМ + WASD, Q/E — высота, колесо — приближение.");
    }

    private Matrix4x4 VP3 => _eye.ViewProjection((float)_sceneWidth/_sceneHeight);
    private Vector2? Screen3(Vector3 point)
    {
        var v = Vector4.Transform(new Vector4(point,1), VP3);
        if (v.W <= 0 || Math.Abs(v.Z)>v.W) return null;
        return new Vector2((1+v.X/v.W)*_sceneWidth/2,(1-v.Y/v.W)*_sceneHeight/2);
    }

    private GameObject? Pick3(Vector2 mouse)
    {
        if (ActiveScene == null || !Matrix4x4.Invert(VP3,out var inverse)) return null;
        Vector3 RayPoint(float z)
        {
            var h = Vector4.Transform(new Vector4(2*mouse.X/_sceneWidth-1,1-2*mouse.Y/_sceneHeight,z,1),inverse);
            return new Vector3(h.X,h.Y,h.Z)/h.W;
        }
        var start = RayPoint(-1);
        var end = RayPoint(1);
        float best = 1;
        GameObject? result = null;
        _pickModels.Clear();
        ActiveScene.FindComponents(_pickModels);
        foreach (var m in _pickModels)
        {
            if (!m.IsActiveAndEnabled || !Matrix4x4.Invert(m.World,out var inv)) continue;
            var origin = Vector3.Transform(start,inv);
            var ray = Vector3.TransformNormal(end-start,inv);
            var mesh = m.Geometry;
            var idx = mesh.Indices;
            // Intersect triangles in model space. The segment parameter is common to all objects.
            for (int i=0; i<idx.Length; i+=3)
            {
                var a = mesh.Vertices[idx[i]].Position;
                var b = mesh.Vertices[idx[i+1]].Position-a;
                var c = mesh.Vertices[idx[i+2]].Position-a;
                var h = Vector3.Cross(ray,c);
                float det = Vector3.Dot(b,h);
                if (Math.Abs(det)<1e-8f) continue;
                var s = origin-a;
                float u = Vector3.Dot(s,h)/det;
                if (u<0 || u>1) continue;
                var q = Vector3.Cross(s,b);
                float v = Vector3.Dot(ray,q)/det;
                if (v<0 || u+v>1) continue;
                float t = Vector3.Dot(c,q)/det;
                if (t<0 || t>=best) continue;
                best = t;
                result = m.GameObject;
            }
        }
        return result;
    }

    private void Input3D(bool hovered,bool active,Vector2 mouse)
    {
        var io = ImGui.GetIO();
        if (!ImGui.IsMouseDown(ImGuiMouseButton.Left) && _drag3 != null)
        {
            _drag3 = null;
            _axis3 = -1;
            CommitUndo();
        }
        if (!hovered && !active) return;
        var forward = Forward3D;
        if (active && ImGui.IsMouseDown(ImGuiMouseButton.Right))
        {
            var d = Gui.V2(io.MouseDelta)*.005f;
            float yaw = MathF.Atan2(forward.X,-forward.Z)+d.X;
            float pitch = Math.Clamp(MathF.Asin(Math.Clamp(forward.Y,-1,1))-d.Y,-1.54f,1.54f);
            forward = new(MathF.Sin(yaw)*MathF.Cos(pitch),MathF.Sin(pitch),-MathF.Cos(yaw)*MathF.Cos(pitch));
            var right = Vector3.Normalize(Vector3.Cross(forward,Vector3.UnitY));
            int Key(ImGuiKey k) => ImGui.IsKeyDown(k) ? 1 : 0;
            _eye.Position += (forward*(Key(ImGuiKey.W)-Key(ImGuiKey.S)) +
                right*(Key(ImGuiKey.D)-Key(ImGuiKey.A)) + Vector3.UnitY*(Key(ImGuiKey.E)-Key(ImGuiKey.Q)))
                * Math.Min(io.DeltaTime,.1f) * (io.KeyShift ? 14 : 4);
            _eye.Target = _eye.Position+forward;
            return;
        }
        if (hovered && io.MouseWheel != 0)
        {
            if (_eye.Orthographic) _eye.Height = Math.Clamp(_eye.Height*MathF.Pow(.88f,io.MouseWheel),.1f,500);
            else { _eye.Position += forward*io.MouseWheel*.6f; _eye.Target = _eye.Position+forward; }
        }
        if (!io.KeyCtrl && !io.WantTextInput && _drag3 == null)
        {
            if (ImGui.IsKeyPressed(ImGuiKey.W,false)) _tool3=0;
            if (ImGui.IsKeyPressed(ImGuiKey.E,false)) _tool3=1;
            if (ImGui.IsKeyPressed(ImGuiKey.R,false)) _tool3=2;
        }
        if (hovered && ImGui.IsMouseClicked(ImGuiMouseButton.Left))
        {
            if (Selected?.GetComponent<Model3D>() is { } model && Screen3(model.World.Translation) is { } center)
            {
                for (int i=0; i<3; i++)
                {
                    if (!Axis3(model,i,center,out var dir,out float pixels)) continue;
                    float t = Vector2.Dot(mouse-center,dir);
                    if (t<9 || t>86 || Vector2.Distance(mouse,center+dir*t)>8) continue;
                    _drag3=model;
                    _axis3=i;
                    _direction3=dir;
                    _pixels3=pixels;
                    _start3=mouse;
                    _initial3=_tool3==0 ? model.Position : _tool3==1 ? model.Rotation : model.Scale;
                    return;
                }
            }
            Selected = Pick3(mouse);
        }
        if (_drag3 is not { } m || m.Owner == null || m.Owner != Selected || _axis3<0) return;
        float delta = Vector2.Dot(mouse-_start3,_direction3);
        float amount = _tool3 switch { 0 => delta/_pixels3, 1 => delta*.8f, _ => delta*.0125f };
        if (io.KeyCtrl)
        {
            float step = _tool3 == 1 ? 15 : .25f;
            amount = MathF.Round(amount/step)*step;
        }
        var value = _initial3+Axes[_axis3]*amount;
        if (_tool3==0) m.Position=value;
        else if (_tool3==1) m.Rotation=value;
        else m.Scale=Vector3.Max(value,new Vector3(.01f));
    }

    private bool Axis3(Model3D m,int index,Vector2 center,out Vector2 direction,out float pixels)
    {
        var axis = Vector3.TransformNormal(Axes[index],m.ParentMatrix);
        var v = (Screen3(m.World.Translation+axis*.05f) ?? center)-center;
        pixels = v.Length()*20;
        direction = pixels>1 ? Vector2.Normalize(v) : default;
        return pixels>1;
    }

    private void Handles3D(SpriteBatch sprites)
    {
        if (Selected?.GetComponent<Model3D>() is not { } model || Screen3(model.World.Translation) is not { } center) return;
        sprites.Begin();
        for (int i=0; i<3; i++)
        {
            if (!Axis3(model,i,center,out var dir,out _)) continue;
            var side = new Vector2(-dir.Y,dir.X);
            var tip = center+dir*76;
            var c = i==_axis3 ? Color.White : Colors3D[i];
            DrawLine(sprites,center,tip,c,3);
            if (_tool3==0)
            {
                DrawLine(sprites,tip,tip-dir*11+side*6,c,3);
                DrawLine(sprites,tip,tip-dir*11-side*6,c,3);
            }
            else if (_tool3==1)
            {
                for (int j=0; j<16; j++)
                {
                    Vector2 P(int k) => tip+new Vector2(MathF.Cos(k*MathF.PI/8),MathF.Sin(k*MathF.PI/8))*7;
                    DrawLine(sprites,P(j),P(j+1),c,2);
                }
            }
            else DrawLine(sprites,tip-side*5,tip+side*5,c,10);
        }
        sprites.End();
    }
}
