using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using Engine.Input;
using Engine.Serialization;
using NativeTransform = Engine.Scenes.Transform;
using NativeObject = Engine.Scenes.GameObject;
using NVector2 = System.Numerics.Vector2;

/* Узкий API для автоматически перенесённых C#-скриптов 2D.
 * В отличие от полноценного UnityCompat этот слой не трогает камеру и нативный рендер.
 * Исходные координаты скрипта: Unity-единицы, Y вверх. Нативная сцена: 100 px/ед., Y вниз. */
namespace Engine.UnityMigration;

[AttributeUsage(AttributeTargets.Field)]
public sealed class SerializeField : Attribute { }

public enum Space { World, Self }

public struct Vector2(float x, float y)
{
    public float x = x, y = y;
    public static Vector2 zero => new(0,0);
    public static Vector2 one => new(1,1);
    public static Vector2 right => new(1,0);
    public static Vector2 left => new(-1,0);
    public static Vector2 up => new(0,1);
    public static Vector2 down => new(0,-1);
    public float sqrMagnitude => x*x+y*y;
    public float magnitude => MathF.Sqrt(sqrMagnitude);
    public Vector2 normalized => magnitude is > .000001f and var m ? this/m : zero;
    public static Vector2 operator +(Vector2 a, Vector2 b) => new(a.x+b.x,a.y+b.y);
    public static Vector2 operator -(Vector2 a, Vector2 b) => new(a.x-b.x,a.y-b.y);
    public static Vector2 operator -(Vector2 a) => new(-a.x,-a.y);
    public static Vector2 operator *(Vector2 a,float b) => new(a.x*b,a.y*b);
    public static Vector2 operator *(float b,Vector2 a) => a*b;
    public static Vector2 operator /(Vector2 a,float b) => new(a.x/b,a.y/b);
    public static float Distance(Vector2 a,Vector2 b) => (a-b).magnitude;
    public static float Dot(Vector2 a,Vector2 b) => a.x*b.x+a.y*b.y;
    public static Vector2 Lerp(Vector2 a,Vector2 b,float t) => a+(b-a)*Mathf.Clamp01(t);
    public static Vector2 MoveTowards(Vector2 current,Vector2 target,float maxDistanceDelta)
    {
        Vector2 delta=target-current;
        return delta.magnitude<=maxDistanceDelta || delta.magnitude==0 ? target : current+delta.normalized*maxDistanceDelta;
    }
}

public struct Vector3(float x, float y, float z)
{
    public float x=x,y=y,z=z;
    public static Vector3 zero => new(0,0,0);
    public static Vector3 one => new(1,1,1);
    public static Vector3 right => new(1,0,0);
    public static Vector3 left => new(-1,0,0);
    public static Vector3 up => new(0,1,0);
    public static Vector3 down => new(0,-1,0);
    public static Vector3 forward => new(0,0,1);
    public static Vector3 back => new(0,0,-1);
    public Vector3(float x,float y) : this(x,y,0) { }
    public float sqrMagnitude => x*x+y*y+z*z;
    public float magnitude => MathF.Sqrt(sqrMagnitude);
    public Vector3 normalized => magnitude is > .000001f and var m ? this/m : zero;
    public static Vector3 operator +(Vector3 a,Vector3 b) => new(a.x+b.x,a.y+b.y,a.z+b.z);
    public static Vector3 operator -(Vector3 a,Vector3 b) => new(a.x-b.x,a.y-b.y,a.z-b.z);
    public static Vector3 operator -(Vector3 a) => new(-a.x,-a.y,-a.z);
    public static Vector3 operator *(Vector3 a,float b) => new(a.x*b,a.y*b,a.z*b);
    public static Vector3 operator *(float b,Vector3 a) => a*b;
    public static Vector3 operator /(Vector3 a,float b) => new(a.x/b,a.y/b,a.z/b);
    public static implicit operator Vector3(Vector2 v) => new(v.x,v.y,0);
    public static implicit operator Vector2(Vector3 v) => new(v.x,v.y);
    public static float Distance(Vector3 a,Vector3 b) => (a-b).magnitude;
    public static float Dot(Vector3 a,Vector3 b) => a.x*b.x+a.y*b.y+a.z*b.z;
    public static Vector3 Lerp(Vector3 a,Vector3 b,float t) => a+(b-a)*Mathf.Clamp01(t);
    public static Vector3 MoveTowards(Vector3 current,Vector3 target,float maxDistanceDelta)
    {
        Vector3 delta=target-current;
        return delta.magnitude<=maxDistanceDelta || delta.magnitude==0 ? target : current+delta.normalized*maxDistanceDelta;
    }
}

public static class Mathf
{
    public const float PI=MathF.PI,Deg2Rad=MathF.PI/180f,Rad2Deg=180f/MathF.PI;
    public static float Abs(float x)=>MathF.Abs(x);
    public static int Abs(int x)=>Math.Abs(x);
    public static float Min(float a,float b)=>MathF.Min(a,b);
    public static int Min(int a,int b)=>Math.Min(a,b);
    public static float Max(float a,float b)=>MathF.Max(a,b);
    public static int Max(int a,int b)=>Math.Max(a,b);
    public static float Clamp(float x,float a,float b)=>Math.Clamp(x,a,b);
    public static int Clamp(int x,int a,int b)=>Math.Clamp(x,a,b);
    public static float Clamp01(float x)=>Math.Clamp(x,0,1);
    public static float Lerp(float a,float b,float t)=>a+(b-a)*Clamp01(t);
    public static float MoveTowards(float current,float target,float maxDelta)=>MathF.Abs(target-current)<=maxDelta?target:current+MathF.Sign(target-current)*maxDelta;
    public static float Sin(float x)=>MathF.Sin(x);
    public static float Cos(float x)=>MathF.Cos(x);
    public static float Sqrt(float x)=>MathF.Sqrt(x);
    public static float Pow(float a,float b)=>MathF.Pow(a,b);
    public static float Atan2(float y,float x)=>MathF.Atan2(y,x);
    public static int RoundToInt(float x)=>(int)MathF.Round(x);
    public static int FloorToInt(float x)=>(int)MathF.Floor(x);
    public static int CeilToInt(float x)=>(int)MathF.Ceiling(x);
    public static bool Approximately(float a,float b)=>MathF.Abs(a-b)<MathF.Max(.000001f*MathF.Max(MathF.Abs(a),MathF.Abs(b)),float.Epsilon*8);
}

public sealed class Transform
{
    private readonly NativeTransform _native;
    internal Transform(NativeTransform native) => _native=native;
    public const float PixelsPerUnit=100;
    private static Vector3 ToUnity(NVector2 v)=>new(v.X/PixelsPerUnit,-v.Y/PixelsPerUnit,0);
    private static NVector2 ToNative(Vector3 v)
    {
        if(MathF.Abs(v.z)>.00001f) throw new NotSupportedException("Перенесённый Transform поддерживает только положение 2D (z = 0).");
        return new(v.x*PixelsPerUnit,-v.y*PixelsPerUnit);
    }
    public Vector3 position { get=>ToUnity(_native.WorldPosition); set=>_native.WorldPosition=ToNative(value); }
    public Vector3 localPosition { get=>ToUnity(_native.Position); set=>_native.Position=ToNative(value); }
    public Vector3 localScale { get=>new(_native.Scale.X,_native.Scale.Y,1); set=>_native.Scale=new(value.x,value.y); }
    public Vector3 eulerAngles { get=>new(0,0,-_native.WorldRotation*Mathf.Rad2Deg); set=>_native.WorldRotation=Rotation(value); }
    public Vector3 localEulerAngles { get=>new(0,0,-_native.Rotation*Mathf.Rad2Deg); set=>_native.Rotation=Rotation(value); }
    private static float Rotation(Vector3 e)
    {
        if(MathF.Abs(e.x)>.00001f||MathF.Abs(e.y)>.00001f) throw new NotSupportedException("Перенесённый Transform поддерживает только поворот вокруг Z.");
        return -e.z*Mathf.Deg2Rad;
    }
    public Vector3 right=>new(MathF.Cos(_native.WorldRotation),-MathF.Sin(_native.WorldRotation),0);
    public Vector3 up=>new(MathF.Sin(_native.WorldRotation),MathF.Cos(_native.WorldRotation),0);
    public void Translate(Vector3 translation,Space relativeTo=Space.Self)
    {
        NVector2 move=ToNative(translation);
        if(relativeTo==Space.Self)
            move=NVector2.Transform(move,System.Numerics.Matrix3x2.CreateRotation(_native.WorldRotation));
        _native.WorldPosition+=move;
    }
    public void Translate(float x,float y,float z,Space relativeTo=Space.Self)=>Translate(new Vector3(x,y,z),relativeTo);
    public void Rotate(Vector3 eulers,Space relativeTo=Space.Self)
    {
        if(relativeTo==Space.Self) _native.Rotation+=Rotation(eulers);
        else _native.WorldRotation+=Rotation(eulers);
    }
    public void Rotate(float x,float y,float z,Space relativeTo=Space.Self)=>Rotate(new Vector3(x,y,z),relativeTo);
    public void Rotate(Vector3 axis,float angle,Space relativeTo=Space.Self)
    {
        if(MathF.Abs(axis.x)>.00001f||MathF.Abs(axis.y)>.00001f||MathF.Abs(axis.z)<.00001f)
            throw new NotSupportedException("Перенесённый Transform поддерживает только поворот вокруг Z.");
        Rotate(0,0,MathF.Sign(axis.z)*angle,relativeTo);
    }
}

public sealed class GameObject
{
    private readonly NativeObject _native;
    internal GameObject(NativeObject native)=>_native=native;
    public string name { get=>_native.Name; set=>_native.Name=value; }
    public string tag { get=>_native.Tag; set=>_native.Tag=value; }
    public bool activeSelf=>_native.IsActive;
    public bool activeInHierarchy=>_native.IsActiveInHierarchy;
    public Transform transform=>new(_native.Transform);
    public bool CompareTag(string other)=>string.Equals(tag,other,StringComparison.Ordinal);
    public void SetActive(bool active)=>_native.IsActive=active;
    public T? GetComponent<T>() where T:class=>_native.GetComponent<T>();
}

public static class Debug
{
    public static void Log(object? message)=>Console.WriteLine(message);
    public static void LogWarning(object? message)=>Console.WriteLine("[Unity migration] "+message);
    public static void LogError(object? message)=>Console.Error.WriteLine(message);
}

public enum KeyCode
{
    A= (int)Key.A,B= (int)Key.B,C= (int)Key.C,D= (int)Key.D,E= (int)Key.E,F= (int)Key.F,G= (int)Key.G,H= (int)Key.H,I= (int)Key.I,J= (int)Key.J,K= (int)Key.K,L= (int)Key.L,M= (int)Key.M,
    N= (int)Key.N,O= (int)Key.O,P= (int)Key.P,Q= (int)Key.Q,R= (int)Key.R,S= (int)Key.S,T= (int)Key.T,U= (int)Key.U,V= (int)Key.V,W= (int)Key.W,X= (int)Key.X,Y= (int)Key.Y,Z= (int)Key.Z,
    Alpha0= (int)Key.D0,Alpha1= (int)Key.D1,Alpha2= (int)Key.D2,Alpha3= (int)Key.D3,Alpha4= (int)Key.D4,Alpha5= (int)Key.D5,Alpha6= (int)Key.D6,
    Alpha7= (int)Key.D7,Alpha8= (int)Key.D8,Alpha9= (int)Key.D9,Space= (int)Key.Space,Escape= (int)Key.Escape,Return= (int)Key.Enter,Tab= (int)Key.Tab,
    LeftArrow= (int)Key.Left,RightArrow= (int)Key.Right,UpArrow= (int)Key.Up,DownArrow= (int)Key.Down,LeftShift= (int)Key.LeftShift,RightShift= (int)Key.RightShift,
    LeftControl= (int)Key.LeftControl,RightControl= (int)Key.RightControl,LeftAlt= (int)Key.LeftAlt,RightAlt= (int)Key.RightAlt
}

public static class Input
{
    private static Keyboard? Keyboard=>MonoBehaviour.CurrentGame?.Keyboard;
    public static bool GetKey(KeyCode key)=>Keyboard?.IsDown((Key)key)==true;
    public static bool GetKeyDown(KeyCode key)=>Keyboard?.WasPressed((Key)key)==true;
    public static bool GetKeyUp(KeyCode key)=>Keyboard?.WasReleased((Key)key)==true;
    public static float GetAxisRaw(string axisName)=>axisName switch
    {
        "Horizontal" => (GetKey(KeyCode.D)||GetKey(KeyCode.RightArrow)?1:0)-(GetKey(KeyCode.A)||GetKey(KeyCode.LeftArrow)?1:0),
        "Vertical" => (GetKey(KeyCode.W)||GetKey(KeyCode.UpArrow)?1:0)-(GetKey(KeyCode.S)||GetKey(KeyCode.DownArrow)?1:0),
        _ => throw new NotSupportedException("Ось Unity не перенесена: "+axisName)
    };
    public static float GetAxis(string axisName)=>GetAxisRaw(axisName);
    public static bool GetButtonDown(string name)=>name=="Jump"?GetKeyDown(KeyCode.Space):throw new NotSupportedException("Кнопка Unity не перенесена: "+name);
    public static bool GetButton(string name)=>name=="Jump"?GetKey(KeyCode.Space):throw new NotSupportedException("Кнопка Unity не перенесена: "+name);
}

public static class Time
{
    public static float deltaTime=>MonoBehaviour.CurrentDelta;
    public static float fixedDeltaTime=>MonoBehaviour.CurrentGame?.Time.FixedDeltaTime??0;
    public static float time=>(float)(MonoBehaviour.CurrentGame?.Time.TotalTime??0);
}

/* Вызовы жизненного цикла привязаны к нативной сцене; за рамками поддержанного поднабора
 * автоматическая миграция не обещает поведения Unity. Код исполняется только после явного подключения. */
public abstract class MonoBehaviour : Scenes.Component, ICustomSerialization
{
    [ThreadStatic] private static Game? s_game;
    [ThreadStatic] private static float s_delta;
    internal static Game? CurrentGame=>s_game;
    internal static float CurrentDelta=>s_delta;
    private Dictionary<string,Action?>? _callbacks;
    private Transform? _transform;
    private GameObject? _object;
    public Transform transform=>_transform??=new(Transform);
    public GameObject gameObject=>_object??=new(GameObject);
    [DontSave] public string name { get=>GameObject.Name; set=>GameObject.Name=value; }
    [DontSave] public string tag { get=>GameObject.Tag; set=>GameObject.Tag=value; }
    [DontSave] public bool enabled { get=>Enabled; set=>Enabled=value; }
    public bool CompareTag(string other)=>gameObject.CompareTag(other);
    public static void print(object? value)=>Debug.Log(value);
    // В исходном C# невидимое имя Time может совпадать с защищённым свойством базового Component.
    protected sealed class TimeView
    {
        public float deltaTime=>UnityMigration.Time.deltaTime;
        public float fixedDeltaTime=>UnityMigration.Time.fixedDeltaTime;
        public float time=>UnityMigration.Time.time;
    }
    private static readonly TimeView s_timeView=new();
    protected new TimeView Time=>s_timeView;
    private Action? FindCallback(string name)
    {
        for(Type? t=GetType();t is not null && t!=typeof(MonoBehaviour);t=t.BaseType)
        {
            MethodInfo? method=t.GetMethod(name,BindingFlags.DeclaredOnly|BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic,null,Type.EmptyTypes,null);
            if(method is not null && method.ReturnType==typeof(void)) return method.CreateDelegate<Action>(this);
        }
        return null;
    }
    private void InvokeCallback(string name,float dt=0)
    {
        _callbacks??=new();
        if(!_callbacks.TryGetValue(name,out var callback)) _callbacks[name]=callback=FindCallback(name);
        if(callback is null)return;
        Game? previous=s_game;float previousDelta=s_delta;
        try {s_game=Game;s_delta=dt;callback();}
        finally{s_game=previous;s_delta=previousDelta;}
    }
    protected internal sealed override void Awake()=>InvokeCallback("Awake");
    protected internal sealed override void Start()=>InvokeCallback("Start");
    protected internal sealed override void Update(float dt)=>InvokeCallback("Update",dt);
    protected internal sealed override void FixedUpdate(float dt)=>InvokeCallback("FixedUpdate",dt);
    protected internal sealed override void LateUpdate(float dt)=>InvokeCallback("LateUpdate",dt);
    protected internal sealed override void OnDestroy()=>InvokeCallback("OnDestroy");

    private IEnumerable<FieldInfo> Fields()
    {
        for(Type? t=GetType();t is not null && t!=typeof(MonoBehaviour);t=t.BaseType)
            foreach(var field in t.GetFields(BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.DeclaredOnly))
                if(!field.IsInitOnly && !field.IsDefined(typeof(NonSerializedAttribute),false)
                    && (field.IsPublic||field.IsDefined(typeof(SerializeField),false)))
                    yield return field;
    }
    public void SaveData(JsonObject data)
    {
        var fields=data["unityFields"] as JsonObject??new JsonObject();
        foreach(var f in Fields())
        {
            object? value=f.GetValue(this);
            switch(value)
            {
                case int i: fields[f.Name]=i;break;
                case float v: if(float.IsFinite(v))fields[f.Name]=v;break;
                case double d: if(double.IsFinite(d))fields[f.Name]=d;break;
                case bool b: fields[f.Name]=b;break;
                case string str: fields[f.Name]=str;break;
                case Vector2 v: fields[f.Name]=new JsonArray(v.x,v.y);break;
                case Vector3 v: fields[f.Name]=new JsonArray(v.x,v.y,v.z);break;
            }
        }
        if(data["unityFields"] is null) data["unityFields"]=fields;
    }
    public void LoadData(JsonObject data)
    {
        if(data["unityFields"] is not JsonObject fields)return;
        foreach(var f in Fields())
        {
            if(fields[f.Name] is not { } value)continue;
            try
            {
                object? converted=f.FieldType==typeof(int)?value.Deserialize<int>():
                    f.FieldType==typeof(float)?value.Deserialize<float>():
                    f.FieldType==typeof(double)?value.Deserialize<double>():
                    f.FieldType==typeof(bool)?value.Deserialize<bool>():
                    f.FieldType==typeof(string)?value.Deserialize<string>():
                    f.FieldType==typeof(Vector2)?new Vector2(value[0]!.Deserialize<float>(),value[1]!.Deserialize<float>()):
                    f.FieldType==typeof(Vector3)?new Vector3(value[0]!.Deserialize<float>(),value[1]!.Deserialize<float>(),value[2]!.Deserialize<float>()):null;
                if(converted is not null)f.SetValue(this,converted);
            }
            catch(Exception e){Console.Error.WriteLine($"[Unity migration] {GetType().Name}.{f.Name}: {e.Message}");}
        }
    }
}
