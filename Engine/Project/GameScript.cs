using System.Numerics;
using System.Runtime.InteropServices;
using Engine.Components;
using Engine.Input;
using Engine.Graphics;
using Engine.Scenes;

namespace Engine.Project;

/// <summary>One object update. Local coordinates, degrees and seconds. Flags use 0 and 1.</summary>
[StructLayout(LayoutKind.Sequential, Pack = 4)]
public struct ScriptFrame
{
    // Wire format v2. Keep the order in sync with ScriptLanguage. One frame = 128 bytes.
    public float Id, Speed, X, Y, Z, Angle, ScaleX, ScaleY, ScaleZ, Pitch, Roll;
    public float State, Destroy, Red, Green, Blue, Alpha;
    public float Dt, Time, Horizontal, Vertical, MouseX, MouseY, MouseDown, MousePressed;
    public float JumpDown, JumpPressed, Is3D, First, Width, Height, Scroll;

    internal static ScriptFrame Inputs(Game game) => new()
    {
        Time = (float)game.Time.TotalTime, Width = game.ScreenWidth, Height = game.ScreenHeight,
        Horizontal = game.Keyboard.Axis(Key.A, Key.D), Vertical = game.Keyboard.Axis(Key.S, Key.W),
        MouseX = game.Mouse.Position.X, MouseY = game.Mouse.Position.Y,
        MouseDown = !game.Mouse.IsOverUI && game.Mouse.IsDown(MouseButton.Left) ? 1 : 0,
        MousePressed = !game.Mouse.IsOverUI && game.Mouse.WasPressed(MouseButton.Left) ? 1 : 0,
        JumpDown = game.Keyboard.IsDown(Key.Space) ? 1 : 0,
        JumpPressed = game.Keyboard.WasPressed(Key.Space) ? 1 : 0, Scroll = game.Mouse.ScrollDelta
    };

    internal readonly bool ValidOutput()
    {
        foreach (float value in MemoryMarshal.Cast<ScriptFrame, float>(new ReadOnlySpan<ScriptFrame>(in this))[..17])
            if (!float.IsFinite(value)) return false;
        return true;
    }
}

/// <summary>Shared 2D and 3D state. Each attached component owns its own Speed and State.</summary>
public abstract class ScriptActor : Component
{
    public float Speed { get; set; } = 90f;
    public float State { get; private set; }
    internal int ScriptId { get; private set; }
    private bool _first;

    protected internal override void Start()
    {
        ScriptId = Scene.NextScriptId();
        State = 0;
        _first = true;
    }

    internal ScriptFrame Capture(ScriptFrame frame, float dt)
    {
        var model = GetComponent<Model3D>();
        var p = model?.Position ?? new Vector3(Transform.Position, 0);
        var s = model?.Scale ?? new Vector3(Transform.Scale, 1);
        var r = model?.Rotation ?? new Vector3(0, Transform.Rotation * (180f / MathF.PI), 0);
        var tint = model?.Tint ?? GetComponent<SpriteRenderer>()?.Color ?? Color.White;
        frame.Id = ScriptId;
        frame.Speed = Speed;
        frame.State = State;
        frame.Dt = dt;
        frame.Is3D = model == null ? 0 : 1;
        frame.First = _first ? 1 : 0;
        (frame.X, frame.Y, frame.Z) = (p.X, p.Y, p.Z);
        (frame.ScaleX, frame.ScaleY, frame.ScaleZ) = (s.X, s.Y, s.Z);
        (frame.Pitch, frame.Angle, frame.Roll) = (r.X, r.Y, r.Z);
        (frame.Red, frame.Green, frame.Blue, frame.Alpha) = (tint.R, tint.G, tint.B, tint.A);
        return frame;
    }

    internal void Apply(in ScriptFrame before, in ScriptFrame after)
    {
        if (Owner == null || Owner.IsDestroyed || ScriptId != before.Id || !IsActiveAndEnabled) return;
        var model = GetComponent<Model3D>();
        if ((model != null) != (before.Is3D != 0)) return;
        if (after.Id != before.Id || !after.ValidOutput())
            throw new InvalidDataException($"Некорректный ответ скрипта {GetType().Name} для объекта {ScriptId}.");
        _first = false;
        State = after.State;
        if (after.Speed != before.Speed) Speed = after.Speed;
        if (after.Destroy != 0) { GameObject.Destroy(); return; }

        // Preserve changes made by physics and other components while the worker was busy.
        var move = new Vector3(after.X - before.X, after.Y - before.Y, after.Z - before.Z);
        var scale = new Vector3(after.ScaleX - before.ScaleX, after.ScaleY - before.ScaleY, after.ScaleZ - before.ScaleZ);
        float turn = after.Angle - before.Angle;
        if (model != null)
        {
            model.Position += move;
            model.Scale += scale;
            model.Rotation += new Vector3(after.Pitch - before.Pitch, turn, after.Roll - before.Roll);
        }
        else
        {
            Transform.Position += new Vector2(move.X, move.Y);
            Transform.Scale += new Vector2(scale.X, scale.Y);
            Transform.Rotation += turn * (MathF.PI / 180f);
        }
        if (before.Red == after.Red && before.Green == after.Green && before.Blue == after.Blue && before.Alpha == after.Alpha) return;
        var tint = new Color(Math.Clamp(after.Red, 0, 1), Math.Clamp(after.Green, 0, 1),
            Math.Clamp(after.Blue, 0, 1), Math.Clamp(after.Alpha, 0, 1));
        if (model != null) model.Tint = tint;
        else if (GetComponent<SpriteRenderer>() is { } sprite) sprite.Color = tint;
    }
}

/// <summary>Native C# entry point for the same frame API used by external scripts.</summary>
public abstract class GameScript : ScriptActor
{
    protected abstract void Tick(ref ScriptFrame frame);

    protected internal sealed override void Update(float dt)
    {
        var before = Capture(ScriptFrame.Inputs(Game), dt);
        var frame = before;
        Tick(ref frame);
        Apply(before, frame);
    }
}
