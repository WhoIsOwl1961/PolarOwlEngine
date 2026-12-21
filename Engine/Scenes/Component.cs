using Engine.Input;
using Engine.Physics;

namespace Engine.Scenes;

/// <summary>
/// Поведение объекта. Наследуйся и переопредели нужные методы:
/// Awake — сразу при добавлении; Start — перед первым обновлением;
/// FixedUpdate — с фиксированным шагом; Update — каждый кадр; LateUpdate — после всех Update (камера);
/// OnDestroy — перед удалением.
/// Физика: OnCollisionEnter / OnCollisionExit — столкновение началось / закончилось;
/// OnTriggerEnter / OnTriggerExit — вошли в триггер / вышли из него (Collider.IsTrigger).
/// </summary>
public abstract class Component
{
    private GameObject? _gameObject;
    private bool _destroyNotified;
    private bool _attachedOnce;
    internal bool Reattached { get; private set; }
    internal bool IsDestroying { get; private set; }

    // Неизвестные/непрочитанные поля сцены сохраняем без потери данных при следующем Save.
    internal System.Text.Json.Nodes.JsonObject? PreservedSceneProperties { get; set; }
    internal Dictionary<string, System.Text.Json.Nodes.JsonNode?>? FailedScenePropertyDefaults { get; set; }

    public GameObject GameObject =>
        _gameObject ?? throw new InvalidOperationException("Компонент ещё не добавлен к объекту (AddComponent).");

    public Transform Transform => GameObject.Transform;

    public Scene Scene => GameObject.Scene;

    /// <summary>Выключенный компонент не обновляется и не рисуется.</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Компонент включён и объект активен.</summary>
    public bool IsActiveAndEnabled => Enabled && _gameObject is { IsActiveInHierarchy: true };

    protected Game Game => Scene.Game;

    protected Keyboard Keyboard => Game.Keyboard;

    protected Mouse Mouse => Game.Mouse;

    protected GameTime Time => Game.Time;

    protected ContentManager Content => Game.Content;

    internal GameObject? Owner => _gameObject;

    internal bool Started { get; set; }

    public T? GetComponent<T>() where T : class => GameObject.GetComponent<T>();

    internal void Attach(GameObject gameObject)
    {
        _gameObject = gameObject;
        Reattached = _attachedOnce;
        _attachedOnce = true;
        _destroyNotified = false;
        Started = false;
    }

    internal void Detach()
    {
        _gameObject = null;
        Started = false;
    }

    internal void NotifyDestroy()
    {
        if (_destroyNotified)
            return;
        _destroyNotified = true;
        IsDestroying = true;
        using var profile = CpuProfiler.Scope(this, "OnDestroy", "Component");
        try { OnDestroy(); }
        finally { IsDestroying = false; }
    }

    protected internal virtual void Awake() { }

    protected internal virtual void Start() { }

    protected internal virtual void FixedUpdate(float dt) { }

    protected internal virtual void Update(float dt) { }

    protected internal virtual void LateUpdate(float dt) { }

    protected internal virtual void OnDestroy() { }

    /// <summary>Коллайдер объекта коснулся другого (вызывается у всех компонентов объекта).</summary>
    protected internal virtual void OnCollisionEnter(Collision collision) { }

    /// <summary>Касание закончилось.</summary>
    protected internal virtual void OnCollisionExit(Collision collision) { }

    /// <summary>Объект вошёл в триггер other (или other вошёл в триггер этого объекта).</summary>
    protected internal virtual void OnTriggerEnter(Collider other) { }

    /// <summary>Объект вышел из триггера.</summary>
    protected internal virtual void OnTriggerExit(Collider other) { }
}
