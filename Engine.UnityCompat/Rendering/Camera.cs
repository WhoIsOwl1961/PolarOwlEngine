using System.Collections.Generic;
using Engine.Graphics;
using EngineScene = Engine.Scenes.Scene;
using NVector2 = System.Numerics.Vector2;

namespace UnityEngine;

public enum CameraClearFlags
{
    Skybox = 1,
    SolidColor = 2,
    Depth = 3,
    Nothing = 4,
}

/// <summary>
/// Ортографическая 2D-камера как в Unity. Здесь — единственное место перевода координат:
/// мир Unity (единицы, Y вверх, поворот против часовой) → пиксели экрана игры (Y вниз).
/// Камера управляет Camera2D сцены движка: позиция, поворот и масштаб осей (высота экрана / (2 · orthographicSize)).
/// Без камеры на сцене: центр мира в центре экрана, 100 пикселей на единицу.
/// </summary>
public sealed class Camera : Behaviour
{
    private static readonly List<Camera> s_all = new();
    private static readonly Camera2D s_scratch = new();

    private float _orthographicSize = -1f;
    private Color _backgroundColor = new(0.19215687f, 0.3019608f, 0.4745098f, 0f);
    private bool _backgroundSet;

    /// <summary>Главная камера сцены (с тегом MainCamera). Если камеры нет — создаётся «Main Camera».</summary>
    public static Camera main => FindMain(UnityRuntime.CurrentScene, create: true);

    public static Camera current => main;

    public static Camera[] allCameras => s_all.FindAll(c => c.isActiveAndEnabled).ToArray();

    public static int allCamerasCount => s_all.FindAll(c => c.isActiveAndEnabled).Count;

    /// <summary>Только ортографическая: перспектива в 2D-движке не поддерживается.</summary>
    public bool orthographic { get; set; } = true;

    /// <summary>Половина высоты экрана в единицах мира. По умолчанию — высота экрана / 200 (100 пикселей на единицу).</summary>
    public float orthographicSize
    {
        get => _orthographicSize > 0f ? _orthographicSize : DefaultOrthographicSize;
        set => _orthographicSize = Mathf.Max(0.0001f, value);
    }

    /// <summary>Цвет фона (заливка экрана игры). Применяется, если его задали.</summary>
    public Color backgroundColor
    {
        get => _backgroundColor;
        set
        {
            _backgroundColor = value;
            _backgroundSet = true;
        }
    }

    public CameraClearFlags clearFlags { get; set; } = CameraClearFlags.SolidColor;

    public float fieldOfView { get; set; } = 60f;

    public float nearClipPlane { get; set; } = 0.3f;

    public float farClipPlane { get; set; } = 1000f;

    public float depth { get; set; } = -1f;

    public int cullingMask { get; set; } = -1;

    public float aspect => (float)Screen.width / Screen.height;

    public int pixelWidth => Screen.width;

    public int pixelHeight => Screen.height;

    public Rect pixelRect => new(0f, 0f, Screen.width, Screen.height);

    public Rect rect { get; set; } = new(0f, 0f, 1f, 1f);

    private static float DefaultOrthographicSize => Screen.height / (2f * UnityRuntime.PixelsPerUnit);

    /// <summary>Пикселей экрана в одной единице мира при этой камере.</summary>
    private float PixelsPerUnitOnScreen => Screen.height / (2f * orthographicSize);

    // ---------- Перевод координат ----------

    /// <summary>Точка экрана (пиксели, (0,0) — левый нижний угол) → мир.</summary>
    public Vector3 ScreenToWorldPoint(Vector3 position)
    {
        var view = BuildView();
        if (!System.Numerics.Matrix3x2.Invert(view, out var inverse))
            return Vector3.zero;
        var world = NVector2.Transform(new NVector2(position.x, Screen.height - position.y), inverse);
        return new Vector3(world.X, world.Y, CameraZ + position.z);
    }

    /// <summary>Точка мира → экран (пиксели, (0,0) — левый нижний угол; z — расстояние от камеры).</summary>
    public Vector3 WorldToScreenPoint(Vector3 position)
    {
        var screen = NVector2.Transform(new NVector2(position.x, position.y), BuildView());
        return new Vector3(screen.X, Screen.height - screen.Y, position.z - CameraZ);
    }

    public Vector3 ViewportToWorldPoint(Vector3 position) =>
        ScreenToWorldPoint(new Vector3(position.x * Screen.width, position.y * Screen.height, position.z));

    public Vector3 WorldToViewportPoint(Vector3 position)
    {
        var screen = WorldToScreenPoint(position);
        return new Vector3(screen.x / Screen.width, screen.y / Screen.height, screen.z);
    }

    public Vector3 ScreenToViewportPoint(Vector3 position) =>
        new(position.x / Screen.width, position.y / Screen.height, position.z);

    public Vector3 ViewportToScreenPoint(Vector3 position) =>
        new(position.x * Screen.width, position.y * Screen.height, position.z);

    private float CameraZ => transform?.position.z ?? 0f;

    /// <summary>Матрица «мир Unity → пиксели экрана игры».</summary>
    private System.Numerics.Matrix3x2 BuildView()
    {
        Configure(s_scratch);
        return s_scratch.GetViewMatrix(Screen.width, Screen.height);
    }

    private void Configure(Camera2D camera)
    {
        var native = NativeTransform;
        camera.Position = native?.WorldPosition ?? NVector2.Zero;
        camera.Rotation = native?.WorldRotation ?? 0f;
        camera.Zoom = 1f;
        float k = PixelsPerUnitOnScreen;
        camera.AxisScale = new NVector2(k, -k);
    }

    // ---------- Связь с камерой сцены ----------

    protected internal override void Awake() => s_all.Add(this);

    protected internal override void OnDestroy() => s_all.Remove(this);

    internal static void ClearRegistry() => s_all.Clear();

    /// <summary>Камера сцены без камеры Unity: (0,0) в центре экрана, Y вверх, 100 пикселей на единицу.</summary>
    internal static void ApplyDefault(EngineScene scene)
    {
        var camera = scene.Camera;
        camera.Position = NVector2.Zero;
        camera.Rotation = 0f;
        camera.Zoom = 1f;
        camera.AxisScale = new NVector2(UnityRuntime.PixelsPerUnit, -UnityRuntime.PixelsPerUnit);
    }

    /// <summary>Перед отрисовкой: камера сцены движка повторяет главную камеру Unity.</summary>
    internal static void ApplyToScene(EngineScene scene)
    {
        var main = FindMain(scene, create: false);
        if (main is null)
        {
            ApplyDefault(scene);
            return;
        }
        main.Configure(scene.Camera);
        if (main._backgroundSet && main.clearFlags == CameraClearFlags.SolidColor && scene.IsLoaded)
        {
            var background = main._backgroundColor;
            background.a = 1f;
            scene.Game.ClearColor = background;
        }
    }

    private static Camera FindMain(EngineScene scene, bool create)
    {
        if (scene is null)
            return null;
        Camera any = null;
        foreach (var camera in s_all)
        {
            var owner = camera.Owner;
            if (owner is null || owner.IsDestroyed || !ReferenceEquals(owner.Scene, scene) || !camera.isActiveAndEnabled)
                continue;
            if (camera.CompareTag("MainCamera"))
                return camera;
            any ??= camera;
        }
        if (any is not null || !create)
            return any;

        // Как в новом проекте Unity: «Main Camera» в (0, 0, -10).
        var holder = new GameObject("Main Camera") { tag = "MainCamera" };
        holder.transform.position = new Vector3(0f, 0f, -10f);
        return holder.AddComponent<Camera>();
    }
}
