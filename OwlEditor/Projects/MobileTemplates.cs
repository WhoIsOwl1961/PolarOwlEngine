using System.Security;
using System.Text.Json.Nodes;
using Engine.Project;
using Engine.Serialization;

namespace OwlEditor;

internal static class MobileTemplates
{
    internal static ProjectTemplate Create(bool game) => new()
    {
        Id = game ? "android-game" : "android-app",
        Title = game ? "Android · игра" : "Android · UI",
        Description = game ? "Лови цель касанием. Play — мышь, APK — сенсорный экран." :
            "Приложение со счётчиком и кнопками. Play — предпросмотр.",
        Scene = _ => new JsonObject
        {
            ["format"] = SceneSerializer.FormatVersion, ["type"] = "scene",
            ["objects"] = new JsonArray(new JsonObject
            {
                ["id"] = 1, ["name"] = "MobileScreen", ["position"] = new JsonArray(0,0),
                ["components"] = new JsonArray(new JsonObject { ["type"] = "OwlMobile.MobileScreen" })
            })
        },
        Scripts = _ => new Dictionary<string,string>
        {
            ["MobileState.cs"] = Shared.Replace("IS_GAME",game ? "true" : "false"),
            ["MobileScreen.cs"] = Preview
        }
    };

    internal static void WriteProject(string folder, ProjectSettings project)
    {
        string dir = Directory.CreateDirectory(Path.Combine(folder, "Android")).FullName;
        string id = "com.nightowl.p" + Guid.NewGuid().ToString("N")[..12];
        File.WriteAllText(Path.Combine(dir,"Mobile.csproj"), $$"""
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0-android</TargetFramework>
    <OutputType>Exe</OutputType>
    <SupportedOSPlatformVersion>24</SupportedOSPlatformVersion>
    <RuntimeIdentifiers>android-arm64;android-x64</RuntimeIdentifiers>
    <ApplicationId>{{id}}</ApplicationId>
    <ApplicationTitle>{{SecurityElement.Escape(project.Name)}}</ApplicationTitle>
    <AndroidPackageFormats>apk</AndroidPackageFormats>
    <AndroidUseAssemblyStore>true</AndroidUseAssemblyStore>
    <EmbedAssembliesIntoApk>true</EmbedAssembliesIntoApk>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>

  </PropertyGroup>
  <ItemGroup>
    <Compile Include="../Scripts/MobileState.cs" Link="MobileState.cs" />
    <AndroidAsset Include="../Assets/Scenes/Main.scene" Link="main.json" />
  </ItemGroup>
</Project>
""");
        File.WriteAllText(Path.Combine(dir,"MainActivity.cs"), AndroidHost);
        File.WriteAllText(Path.Combine(dir,"README.md"), """
# Android
В редакторе откройте «Проект → Собрать APK». Сборка Debug для ARM64 и x64
требует .NET с поддержкой Android, JDK и Android SDK.
Результат в Build/Android. Из командной строки используйте OwlEditor.exe --build-apk "путь к проекту".
Установочный файл оканчивается на -Signed.apk. Для публикации нужен собственный ключ.

Общий код двух платформ находится в Scripts/MobileState.cs.
В сцене Assets/Scenes/Main.scene объект MobileScreen задаёт заголовок и шаг счёта.
Сохраните сцену перед сборкой. Отрисовка для Windows — Scripts/MobileScreen.cs,
для Android — MainActivity.cs. Другие объекты сцены, скрипты Windows и 3D не экспортируются.
""");
    }

    private const string Shared = """
namespace OwlMobile;

public sealed class MobileState
{
    public static bool IsGame => IS_GAME;
    public static string DefaultTitle => IsGame ? "Поймай квадрат" : "Счётчик";
    public int Score { get; private set; }
    public float X { get; private set; } = .5f;
    public float Y { get; private set; } = .47f;
    public const float Side = .17f;
    public void Reset() { Score = 0; X = .5f; Y = .47f; }
    public void Add(int step)
    {
        Score += step;
        if (!IsGame) return;
        X = .14f + Random.Shared.NextSingle() * .72f;
        Y = .34f + Random.Shared.NextSingle() * .37f;
    }
    public bool Tap(float x,float y,float width,float height,int step)
    {
        if (x >= .25f*width && x <= .75f*width && y >= .84f*height && y <= .95f*height)
        {
            Reset();
            return true;
        }
        float half = Side*Math.Min(width,height)/2;
        bool hit = IsGame ? Math.Abs(x-X*width)<=half && Math.Abs(y-Y*height)<=half
            : x>=.2f*width && x<=.8f*width && y>=.42f*height && y<=.6f*height;
        if (hit) Add(step);
        return hit;
    }
}
""";

    private const string Preview = """
using Engine.Scenes;
using Engine.Input;
using Engine.Graphics;
using System.Numerics;

namespace OwlMobile;

public sealed class MobileScreen : Component, IRenderable
{
    public string Heading { get; set; } = MobileState.DefaultTitle;
    public int Step { get; set; } = 1;
    public int Layer => 0;
    public float SortKey => 0;
    public bool ScreenSpace => true;
    private readonly MobileState state = new();

    protected override void Update(float dt)
    {
        if (Mouse.WasPressed(MouseButton.Left))
            state.Tap(Mouse.Position.X,Mouse.Position.Y,Game.ScreenWidth,Game.ScreenHeight,Step);
    }

    public void Render(SpriteBatch sprites)
    {
        float w=Game.ScreenWidth, h=Game.ScreenHeight, unit=Math.Min(w,h);
        var font=Game.Content.DefaultFont;
        var mint=new Color(.18f,.89f,.72f);
        var dark=new Color(.05f,.08f,.16f);
        void Text(string s,float y,float size,Color c)
        {
            float scale=unit*size/font.Size;
            float width=font.MeasureString(s).X*scale;
            sprites.DrawString(font,s,new Vector2((w-width)/2,h*y-unit*size/2),c,scale);
        }
        sprites.DrawRect(Vector2.Zero,new Vector2(w,h),dark);
        Text(Heading,.09f,.055f,Color.White);
        Text(state.Score.ToString(),.21f,.1f,mint);
        if (MobileState.IsGame)
        {
            float side=unit*MobileState.Side;
            sprites.DrawRect(new Vector2(state.X*w-side/2,state.Y*h-side/2),new Vector2(side),mint);
        }
        else
        {
            sprites.DrawRect(new Vector2(.2f*w,.42f*h),new Vector2(.6f*w,.18f*h),mint);
            Text("Добавить",.51f,.055f,dark);
        }
        sprites.DrawRect(new Vector2(.25f*w,.84f*h),new Vector2(.5f*w,.11f*h),new Color(.14f,.22f,.36f));
        Text("Сброс",.895f,.045f,Color.White);
    }
}
""";
    private const string AndroidHost = """
using Android.App;
using Android.OS;
using Android.Views;
using Android.Widget;
using Android.Graphics;
using System.Text.Json.Nodes;

namespace OwlMobile;

[Activity(MainLauncher=true, Exported=true, Theme="@android:style/Theme.Material.NoActionBar",
    ConfigurationChanges=Android.Content.PM.ConfigChanges.Orientation | Android.Content.PM.ConfigChanges.ScreenSize)]
public sealed class MainActivity : Activity
{
    protected override void OnCreate(Bundle? saved)
    {
        base.OnCreate(saved);
        using var file = Assets!.Open("main.json");
        var objects = JsonNode.Parse(file)!["objects"]!.AsArray();
        var config = objects.SelectMany(o => o!["components"]?.AsArray() ?? new JsonArray())
            .FirstOrDefault(c => c?["type"]?.GetValue<string>() == "OwlMobile.MobileScreen");
        string title = config?["Heading"]?.GetValue<string>() ?? MobileState.DefaultTitle;
        int step = config?["Step"]?.GetValue<int>() ?? 1;
        var state = new MobileState();
        var root = new LinearLayout(this) { Orientation = Orientation.Vertical };
        root.SetFitsSystemWindows(true);
        root.SetBackgroundColor(Color.Rgb(13,20,41));
        SetContentView(root);
        if (MobileState.IsGame)
        {
            root.AddView(new Board(this,state,title,step),-1,-1);
            return;
        }
        root.SetGravity(GravityFlags.Center);
        var label = new TextView(this) { Text=title, TextSize=26, Gravity=GravityFlags.Center };
        var count = new TextView(this) { Text="0", TextSize=54, Gravity=GravityFlags.Center };
        count.SetTextColor(Color.Rgb(46,227,184));
        var plus = new Button(this) { Text="Добавить" };
        var clear = new Button(this) { Text="Сброс" };
        void Refresh() => count.Text=state.Score.ToString();
        plus.Click += (_,_) => { state.Add(step); Refresh(); };
        clear.Click += (_,_) => { state.Reset(); Refresh(); };
        foreach (var view in new View[] { label,count,plus,clear }) root.AddView(view,-1,-2);
    }
}

internal sealed class Board(Activity activity, MobileState state, string title, int step) : View(activity)
{
    private readonly Paint ink = new(PaintFlags.AntiAlias) { TextAlign=Paint.Align.Center };
    protected override void OnDraw(Canvas canvas)
    {
        float w=Width,h=Height,u=Math.Min(w,h);
        ink.Color=Color.White;
        ink.TextSize=.055f*u;
        canvas.DrawText(title,w/2,.11f*h,ink);
        ink.Color=Color.Rgb(46,227,184);
        ink.TextSize=.1f*u;
        canvas.DrawText(state.Score.ToString(),w/2,.24f*h,ink);
        float r=MobileState.Side*u/2,x=state.X*w,y=state.Y*h;
        canvas.DrawRect(x-r,y-r,x+r,y+r,ink);
        ink.Color=Color.Rgb(36,56,92);
        canvas.DrawRect(.25f*w,.84f*h,.75f*w,.95f*h,ink);
        ink.Color=Color.White;
        ink.TextSize=.045f*u;
        canvas.DrawText("Сброс",w/2,.91f*h,ink);
    }
    public override bool OnTouchEvent(MotionEvent? e)
    {
        if (e?.ActionMasked == MotionEventActions.Down && state.Tap(e.GetX(),e.GetY(),Width,Height,step))
            Invalidate();
        return true;
    }
}
""";
}
