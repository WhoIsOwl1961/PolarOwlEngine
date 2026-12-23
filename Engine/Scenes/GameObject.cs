using System.Diagnostics.CodeAnalysis;

namespace Engine.Scenes;

/*
 * Объект сцены: имя, тег, Transform и набор компонентов.
 * Создаётся через scene.CreateGameObject(...), удаляется через Destroy().
 */
public sealed class GameObject
{
    private readonly List<Component> _components = new();

    internal GameObject(Scene scene, string name)
    {
        Scene = scene;
        Name = name;
        Transform = new Transform(this);
    }

    public string Name { get; set; }

    /* Тег для поиска групп объектов: «Enemy», «Coin» и т. п. */
    public string Tag { get; set; } = "";

    public Scene Scene { get; }

    public Transform Transform { get; }

    /* Включён ли сам объект. Выключенный объект и его дети не обновляются и не рисуются. */
    public bool IsActive { get; set; } = true;

    /* Объект удалён (или будет удалён в конце кадра). */
    public bool IsDestroyed { get; internal set; }

    /* Включён ли объект с учётом всех родителей. */
    public bool IsActiveInHierarchy
    {
        get
        {
            for (Transform? t = Transform; t is not null; t = t.Parent)
            {
                if (!t.GameObject.IsActive || t.GameObject.IsDestroyed)
                    return false;
            }
            return true;
        }
    }

    public IReadOnlyList<Component> Components => _components;

    internal List<Component> ComponentList => _components;

    /* Добавить компонент: go.AddComponent<PlayerController>(). */
    public T AddComponent<T>() where T : Component, new() => AddComponent(new T());

    /* Добавить готовый компонент с настройками: go.AddComponent(new SpriteRenderer { Texture = tex }). */
    public T AddComponent<T>(T component) where T : Component
    {
        ArgumentNullException.ThrowIfNull(component);
        if (component.Owner is not null)
            throw new InvalidOperationException("Этот компонент уже добавлен к объекту.");
        if (IsDestroyed)
            throw new InvalidOperationException($"Объект «{Name}» удалён, к нему нельзя добавлять компоненты.");

        component.Attach(this);
        _components.Add(component);
        Scene.RegisterComponent(component);
        if (!Scene.EditMode)
        {
            using var profile = CpuProfiler.Scope(component, "Awake", "Component");
            try { component.Awake(); } // в режиме правки свой код компонентов не запускается
            catch
            {
                try { RemoveComponent(component); }
                catch (Exception exception) { Console.Error.WriteLine($"[Scene] Очистка после Awake: {exception}"); }
                throw;
            }
        }
        return component;
    }

    /*
     * Убрать компонент с объекта (вызывается его OnDestroy). Объект остаётся.
     * Transform убрать нельзя — он не компонент.
     */
    public bool RemoveComponent(Component component)
    {
        if (component is null || !ReferenceEquals(component.Owner, this) || component.IsDestroying
            || !_components.Remove(component))
            return false;
        try
        {
            if (!Scene.EditMode)
                component.NotifyDestroy();
        }
        finally
        {
            component.Detach(); // сцена сама выкинет его из своих списков
        }
        return true;
    }

    /*
     * Сохранять объект в файл сцены (редактор, SceneSerializer). Выключи для временных объектов,
     * которые создаёт код: подсказки, эффекты, метки.
     */
    public bool SaveWithScene { get; set; } = true;

    /*
     * Компоненты из файла, чьих типов сейчас нет (скрипт не скомпилировался или переименован).
     * Их данные хранятся как есть и записываются обратно при сохранении — ничего не теряется.
     */
    internal List<System.Text.Json.Nodes.JsonObject>? MissingComponents { get; set; }

    /* Первый компонент нужного типа или null. */
    public T? GetComponent<T>() where T : class
    {
        foreach (var component in _components)
        {
            if (component is T match)
                return match;
        }
        return null;
    }

    public bool TryGetComponent<T>([MaybeNullWhen(false)] out T component) where T : class
    {
        component = GetComponent<T>();
        return component is not null;
    }

    /* Все компоненты нужного типа — дописываются в список results. */
    public void GetComponents<T>(List<T> results) where T : class
    {
        foreach (var component in _components)
        {
            if (component is T match)
                results.Add(match);
        }
    }

    /* Компонент на самом объекте или на ком-то из его потомков. */
    public T? GetComponentInChildren<T>() where T : class
    {
        var own = GetComponent<T>();
        if (own is not null)
            return own;
        var children = Transform.Children;
        for (int i = 0; i < children.Count; i++)
        {
            var found = children[i].GameObject.GetComponentInChildren<T>();
            if (found is not null)
                return found;
        }
        return null;
    }

    /* Прямой потомок с таким именем. */
    public GameObject? FindChild(string name)
    {
        var children = Transform.Children;
        for (int i = 0; i < children.Count; i++)
        {
            var child = children[i].GameObject;
            if (child.Name == name && !child.IsDestroyed)
                return child;
        }
        return null;
    }

    /* Удалить объект вместе с детьми (в конце текущего шага). */
    public void Destroy() => Scene.Destroy(this);

    public override string ToString() => Name;
}
