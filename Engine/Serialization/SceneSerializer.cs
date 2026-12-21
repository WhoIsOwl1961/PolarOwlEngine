using System.Globalization;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Engine.Audio;
using Engine.Graphics;
using Engine.Physics;
using Engine.Scenes;

namespace Engine.Serialization;

/// <summary>
/// Сцены и префабы в JSON. Сохраняются объекты (имя, тег, активность, иерархия, Transform)
/// и их компоненты со всеми публичными свойствами. Ресурсы хранятся ключами Content
/// (путь к файлу), ссылки на объекты (CameraFollow.Target) — номерами объектов.
///   SceneSerializer.Save(scene, "Assets/Scenes/level1.scene");
///   Game.LoadScene(new FileScene("Scenes/level1.scene"));
/// </summary>
public static class SceneSerializer
{
    public const int FormatVersion = 1;

    private static readonly JsonSerializerOptions s_writeOptions = new() { WriteIndented = true };

    // ---------- Сохранение ----------

    /// <summary>Сцена целиком: камера, цвет фона, гравитация и все объекты с SaveWithScene = true.</summary>
    public static JsonObject SaveScene(Scene scene)
    {
        var roots = scene.Objects.Where(o => !o.IsDestroyed && o.SaveWithScene && o.Transform.Parent is null);
        var root = new JsonObject
        {
            ["format"] = FormatVersion,
            ["type"] = "scene",
            ["camera"] = new JsonObject
            {
                ["position"] = Encode(scene.Camera.Position),
                ["zoom"] = scene.Camera.Zoom,
                ["rotation"] = scene.Camera.Rotation,
            },
        };
        if (scene.IsLoaded)
            root["clearColor"] = Encode(scene.Game.ClearColor);
        if (scene.HasPhysics)
            root["gravity"] = Encode(scene.Physics.Gravity);
        root["objects"] = SaveObjects(roots);
        return root;
    }

    /// <summary>Объект с детьми — для префаба.</summary>
    public static JsonObject SavePrefab(GameObject gameObject) => new()
    {
        ["format"] = FormatVersion,
        ["type"] = "prefab",
        ["objects"] = SaveObjects([gameObject]),
    };

    public static string ToJson(JsonObject data) => data.ToJsonString(s_writeOptions);

    /// <summary>Копия данных через текст — так значения читаются ровно как из файла.</summary>
    public static JsonObject Clone(JsonObject data) => (JsonObject)JsonNode.Parse(data.ToJsonString())!;

    /// <summary>Записать сцену в файл (папки создаются сами).</summary>
    public static void Save(Scene scene, string path) => WriteFile(path, ToJson(SaveScene(scene)));

    internal static void WriteFile(string path, string json)
    {
        string? directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
            Directory.CreateDirectory(directory);
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(System.Text.Encoding.UTF8.GetBytes(json));
                stream.Flush(true);
            }
            if (File.Exists(path))
                File.Replace(temp, path, path + ".bak");
            else
                File.Move(temp, path);
        }
        finally
        {
            File.Delete(temp);
        }
    }

    private static JsonArray SaveObjects(IEnumerable<GameObject> roots)
    {
        // Сначала раздаём номера (родители раньше детей), потом пишем — так ссылки
        // на объекты работают в любую сторону.
        var ordered = new List<GameObject>();
        foreach (var root in roots)
            Collect(root, ordered);
        var ids = new Dictionary<GameObject, int>(ReferenceEqualityComparer.Instance);
        for (int i = 0; i < ordered.Count; i++)
            ids[ordered[i]] = i + 1;

        var array = new JsonArray();
        foreach (var gameObject in ordered)
            array.Add(SaveObject(gameObject, ids));
        return array;
    }

    private static void Collect(GameObject gameObject, List<GameObject> into)
    {
        if (gameObject.IsDestroyed || !gameObject.SaveWithScene)
            return;
        into.Add(gameObject);
        foreach (var child in gameObject.Transform.Children)
            Collect(child.GameObject, into);
    }

    private static JsonObject SaveObject(GameObject gameObject, Dictionary<GameObject, int> ids)
    {
        var transform = gameObject.Transform;
        var data = new JsonObject
        {
            ["id"] = ids[gameObject],
            ["name"] = gameObject.Name,
        };
        if (transform.Parent is { } parent && ids.TryGetValue(parent.GameObject, out int parentId))
            data["parent"] = parentId;
        if (!string.IsNullOrEmpty(gameObject.Tag))
            data["tag"] = gameObject.Tag;
        if (!gameObject.IsActive)
            data["active"] = false;
        data["position"] = Encode(transform.Position);
        if (transform.Rotation != 0f)
            data["rotation"] = transform.Rotation;
        if (transform.Scale != Vector2.One)
            data["scale"] = Encode(transform.Scale);

        var components = new JsonArray();
        foreach (var component in gameObject.Components)
            components.Add(SaveComponent(component, ids));
        // Компоненты, чьих скриптов сейчас нет, — как были в файле.
        if (gameObject.MissingComponents is { } missing)
        {
            foreach (var data2 in missing)
                components.Add(data2.DeepClone());
        }
        data["components"] = components;
        return data;
    }

    private static JsonObject SaveComponent(Component component, Dictionary<GameObject, int> ids)
    {
        var type = component.GetType();
        var data = component.PreservedSceneProperties is { } preserved
            ? (JsonObject)preserved.DeepClone() : new JsonObject();
        data["type"] = type.FullName;
        if (!component.Enabled)
            data["enabled"] = false;
        else
            data.Remove("enabled");

        var defaults = ComponentRegistry.GetDefaultInstance(type);
        foreach (var property in ComponentRegistry.GetProperties(type))
        {
            JsonNode? value;
            try
            {
                value = EncodeValue(property.GetValue(component), property.Type, ids);
            }
            catch (Exception exception)
            {
                Console.WriteLine($"[Scene] {type.Name}.{property.Name}: не удалось сохранить ({exception.Message}).");
                continue;
            }
            if (data.ContainsKey(property.Name)
                && (component.FailedScenePropertyDefaults is null
                    || !component.FailedScenePropertyDefaults.TryGetValue(property.Name, out var originalDefault)
                    || JsonNode.DeepEquals(value, originalDefault)))
                continue; // не заменяем неизвестное значение на default, пока пользователь его не изменил
            data.Remove(property.Name);
            if (defaults is not null && IsDefault(value, defaults, property, ids))
                continue; // значение по умолчанию — не пишем, файл короче
            data[property.Name] = value;
        }

        if (component is ICustomSerialization custom)
            custom.SaveData(data);
        return data;
    }

    private static bool IsDefault(JsonNode? value, Component defaults, ComponentProperty property, Dictionary<GameObject, int> ids)
    {
        try
        {
            return JsonNode.DeepEquals(value, EncodeValue(property.GetValue(defaults), property.Type, ids));
        }
        catch (Exception)
        {
            return false; // не смогли узнать значение по умолчанию — значит, сохраняем
        }
    }

    // ---------- Загрузка ----------

    /// <summary>Создать в сцене объекты из сохранённой сцены (и применить камеру, фон, гравитацию).</summary>
    public static IReadOnlyList<GameObject> LoadInto(Scene scene, JsonObject data)
    {
        using var profile = CpuProfiler.Scope("Scene.Deserialize");
        List<ObjectData> objects;
        using (CpuProfiler.Scope("Scene.ValidateObjects")) objects = ValidateObjects(data);
        if (data["camera"] is JsonObject camera)
        {
            scene.Camera.Position = DecodeVector2(camera["position"]);
            scene.Camera.Zoom = camera["zoom"]?.GetValue<float>() ?? 1f;
            scene.Camera.Rotation = camera["rotation"]?.GetValue<float>() ?? 0f;
        }
        if (data["clearColor"] is { } clearColor && scene.IsLoaded)
            scene.Game.ClearColor = DecodeColor(clearColor);
        if (data["gravity"] is { } gravity)
            scene.Physics.Gravity = DecodeVector2(gravity);

        return LoadObjects(scene, objects, null, null);
    }

    /// <summary>Создать объекты префаба. Корень встаёт в position (если задана) и вкладывается в parent.</summary>
    public static GameObject? Instantiate(Scene scene, JsonObject prefabData, Vector2? position = null, GameObject? parent = null)
    {
        var created = LoadObjects(scene, ValidateObjects(prefabData), position, parent);
        return created.FirstOrDefault(gameObject => ReferenceEquals(gameObject.Transform.Parent, parent?.Transform));
    }

    private sealed record ObjectData(JsonObject Data, int? Id, int? Parent, string Name, string Tag,
        bool Active, Vector2 Position, float Rotation, Vector2 Scale);

    private static List<ObjectData> ValidateObjects(JsonObject document)
    {
        if (document["objects"] is null)
            return [];
        if (document["objects"] is not JsonArray array)
            throw new InvalidDataException("Scene objects must be an array.");

        List<ObjectData> result = [];
        Dictionary<int, int?> parents = new();
        foreach (var node in array)
        {
            if (node is not JsonObject data)
                throw new InvalidDataException("Scene object must be a JSON object.");
            int? id = data["id"]?.GetValue<int>();
            int? parent = data["parent"]?.GetValue<int>();
            if (id is int value && (value <= 0 || !parents.TryAdd(value, parent)))
                throw new InvalidDataException($"Invalid or duplicate scene object ID: {value}");
            result.Add(new(data, id, parent,
                data["name"]?.GetValue<string>() ?? "GameObject", data["tag"]?.GetValue<string>() ?? "",
                data["active"]?.GetValue<bool>() ?? true, DecodeVector2(data["position"]),
                data["rotation"]?.GetValue<float>() ?? 0f,
                data["scale"] is { } scale ? DecodeVector2(scale) : Vector2.One));
        }

        foreach (var item in result)
            if (item.Parent is int parent && !parents.ContainsKey(parent))
                throw new InvalidDataException($"Unknown scene parent ID: {parent}");

        // Проверяем циклы до изменения сцены. Каждый узел обрабатывается один раз.
        HashSet<int> finished = new();
        foreach (int id in parents.Keys)
        {
            HashSet<int> chain = new();
            for (int? next = id; next is int current && !finished.Contains(current); next = parents[current])
                if (!chain.Add(current))
                    throw new InvalidDataException($"Cyclic scene hierarchy at ID: {current}");
            finished.UnionWith(chain);
        }
        return result;
    }

    private static List<GameObject> LoadObjects(Scene scene, List<ObjectData> objects, Vector2? rootPosition, GameObject? rootParent)
    {
        using var profile = CpuProfiler.Scope("Scene.InstantiateObjects");
        if (rootParent is not null && (rootParent.Scene != scene || rootParent.IsDestroyed))
            throw new ArgumentException("Prefab parent must belong to this scene.", nameof(rootParent));
        var created = new List<GameObject>();
        var byId = new Dictionary<int, GameObject>();
        var pending = new List<(GameObject Object, JsonObject Data)>();

        // 1. Создаём все объекты, затем связываем иерархию независимо от порядка в файле.
        foreach (var item in objects)
        {
            var gameObject = scene.CreateGameObject(item.Name);
            gameObject.Tag = item.Tag;
            gameObject.IsActive = item.Active;
            var transform = gameObject.Transform;
            transform.Position = item.Parent is null && rootPosition is { } position ? position : item.Position;
            transform.Rotation = item.Rotation;
            transform.Scale = item.Scale;
            if (item.Id is int id)
                byId.Add(id, gameObject);
            created.Add(gameObject);
            pending.Add((gameObject, item.Data));
        }
        for (int i = 0; i < objects.Count; i++)
        {
            var parent = objects[i].Parent is int parentId ? byId[parentId] : rootParent;
            created[i].Transform.SetParent(parent?.Transform, keepWorldPosition: false);
        }

        // 2. Компоненты: свойства ставятся до AddComponent, чтобы Awake (тело физики, коллайдер) их уже видел.
        var reverseIds = byId.ToDictionary(pair => pair.Value, pair => pair.Key);
        foreach (var (gameObject, data) in pending)
        {
            if (data["components"] is not JsonArray components)
                continue;
            foreach (var node in components)
            {
                if (node is JsonObject componentData)
                    LoadComponent(scene, gameObject, componentData, byId, reverseIds);
            }
        }
        return created;
    }

    private static void LoadComponent(Scene scene, GameObject gameObject, JsonObject data,
        Dictionary<int, GameObject> byId, Dictionary<GameObject, int> reverseIds)
    {
        string typeName = data["type"]?.GetValue<string>() ?? "";
        var type = ComponentRegistry.FindType(typeName);
        if (type is null)
        {
            Console.WriteLine($"[Scene] Объект «{gameObject.Name}»: компонент «{typeName}» не найден (скрипт не скомпилирован?) — его данные сохранятся как есть.");
            (gameObject.MissingComponents ??= new()).Add((JsonObject)data.DeepClone());
            return;
        }

        Component component;
        try
        {
            component = (Component)Activator.CreateInstance(type)!;
        }
        catch (Exception exception)
        {
            (gameObject.MissingComponents ??= new()).Add((JsonObject)data.DeepClone());
            Console.WriteLine($"[Scene] Не удалось создать {type.Name}: {exception.Message}");
            return;
        }

        try
        {
            component.Enabled = data["enabled"]?.GetValue<bool>() ?? true;
        }
        catch (Exception exception)
        {
            (gameObject.MissingComponents ??= new()).Add((JsonObject)data.DeepClone());
            Console.Error.WriteLine($"[Scene] Invalid enabled flag: {exception.Message}");
            return;
        }

        component.PreservedSceneProperties = (JsonObject)data.DeepClone();
        component.PreservedSceneProperties.Remove("type");
        component.PreservedSceneProperties.Remove("enabled");
        foreach (var property in ComponentRegistry.GetProperties(type))
        {
            if (!data.TryGetPropertyValue(property.Name, out var value))
                continue;
            try
            {
                var decoded = DecodeValue(value, property.Type, scene, byId);
                if (decoded is null && value is not null)
                    throw new InvalidDataException("Unresolved asset or reference.");
                property.SetValue(component, decoded);
                component.PreservedSceneProperties.Remove(property.Name);
            }
            catch (Exception exception)
            {
                Console.WriteLine($"[Scene] {type.Name}.{property.Name}: не удалось прочитать ({exception.Message}). Данные сохранены.");
                try
                {
                    (component.FailedScenePropertyDefaults ??= new())[property.Name] =
                        EncodeValue(property.GetValue(component), property.Type, reverseIds);
                }
                catch (Exception) { /* raw value stays preserved */ }
            }
        }

        try
        {
            if (component is ICustomSerialization custom)
                custom.LoadData(data);
            gameObject.AddComponent(component);
        }
        catch (Exception exception)
        {
            (gameObject.MissingComponents ??= new()).Add((JsonObject)data.DeepClone());
            Console.Error.WriteLine($"[Scene] Не удалось загрузить {type.Name}; исходные данные сохранены: {exception}");
        }
    }

    // ---------- Значения ----------

    /// <summary>Значение свойства → JSON.</summary>
    public static JsonNode? EncodeValue(object? value, Type type, IReadOnlyDictionary<GameObject, int>? ids = null)
    {
        if (value is null)
            return null;
        var underlying = Nullable.GetUnderlyingType(type) ?? type;
        return value switch
        {
            bool b => JsonValue.Create(b),
            int i => JsonValue.Create(i),
            float f => JsonValue.Create(f),
            double d => JsonValue.Create(d),
            string s => JsonValue.Create(s),
            Enum e => JsonValue.Create(e.ToString()),
            Vector2 v => Encode(v),
            Vector3 v => new JsonArray(v.X, v.Y, v.Z),
            Color c => Encode(c),
            RectInt r => new JsonArray(r.X, r.Y, r.Width, r.Height),
            RectF r => new JsonArray(r.X, r.Y, r.Width, r.Height),
            Texture t => AssetKey(t.AssetKey),
            Font f => AssetKey(f.AssetKey),
            SpriteSheet s => AssetKey(s.AssetKey),
            SoundEffect s => AssetKey(s.AssetKey),
            Transform t => ids is not null && ids.TryGetValue(t.GameObject, out int id) ? JsonValue.Create(id) : null,
            GameObject g => ids is not null && ids.TryGetValue(g, out int id) ? JsonValue.Create(id) : null,
            _ => throw new NotSupportedException($"тип {underlying.Name} не сохраняется"),
        };
    }

    private static JsonNode? AssetKey(string? key) => key is null ? null : JsonValue.Create(key);

    /// <summary>JSON → значение свойства.</summary>
    public static object? DecodeValue(JsonNode? node, Type type, Scene scene, IReadOnlyDictionary<int, GameObject>? byId = null)
    {
        var underlying = Nullable.GetUnderlyingType(type);
        if (node is null)
            return underlying is not null || !type.IsValueType ? null : Activator.CreateInstance(type);
        var target = underlying ?? type;

        if (target == typeof(bool)) return node.GetValue<bool>();
        if (target == typeof(int)) return node.GetValue<int>();
        if (target == typeof(float)) return node.GetValue<float>();
        if (target == typeof(double)) return node.GetValue<double>();
        if (target == typeof(string)) return node.GetValue<string>();
        if (target.IsEnum) return Enum.Parse(target, node.GetValue<string>(), ignoreCase: true);
        if (target == typeof(Vector3) && node is JsonArray xyz && xyz.Count == 3)
            return new Vector3(xyz[0]!.GetValue<float>(), xyz[1]!.GetValue<float>(), xyz[2]!.GetValue<float>());
        if (target == typeof(Vector2)) return DecodeVector2(node);
        if (target == typeof(Color)) return DecodeColor(node);
        if (target == typeof(RectInt))
        {
            var a = node.AsArray();
            return new RectInt(a[0]!.GetValue<int>(), a[1]!.GetValue<int>(), a[2]!.GetValue<int>(), a[3]!.GetValue<int>());
        }
        if (target == typeof(RectF))
        {
            var a = node.AsArray();
            return new RectF(a[0]!.GetValue<float>(), a[1]!.GetValue<float>(), a[2]!.GetValue<float>(), a[3]!.GetValue<float>());
        }
        if (ComponentRegistry.IsAssetType(target))
        {
            var asset = scene.Game.Content.ResolveAsset(node.GetValue<string>());
            return asset is not null && target.IsInstanceOfType(asset) ? asset : null;
        }
        if (ComponentRegistry.IsReferenceType(target))
        {
            if (byId is null || !byId.TryGetValue(node.GetValue<int>(), out var referenced))
                return null;
            return target == typeof(Transform) ? referenced.Transform : referenced;
        }
        throw new NotSupportedException($"тип {target.Name} не читается");
    }

    private static JsonArray Encode(Vector2 v) => new(Round(v.X), Round(v.Y));

    private static JsonValue Encode(Color c) => JsonValue.Create(
        "#" + ToByte(c.R).ToString("X2") + ToByte(c.G).ToString("X2") + ToByte(c.B).ToString("X2") + ToByte(c.A).ToString("X2"));

    private static byte ToByte(float channel) => (byte)Math.Clamp(MathF.Round(channel * 255f), 0f, 255f);

    private static float Round(float value) => MathF.Round(value, 4);

    private static Vector2 DecodeVector2(JsonNode? node)
    {
        if (node is JsonArray a && a.Count >= 2)
            return new Vector2(a[0]!.GetValue<float>(), a[1]!.GetValue<float>());
        return Vector2.Zero;
    }

    private static Color DecodeColor(JsonNode node)
    {
        if (node is JsonArray a && a.Count >= 3)
            return new Color(a[0]!.GetValue<float>(), a[1]!.GetValue<float>(), a[2]!.GetValue<float>(), a.Count > 3 ? a[3]!.GetValue<float>() : 1f);

        string hex = node.GetValue<string>().TrimStart('#');
        uint value = uint.Parse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        if (hex.Length <= 6)
            value = (value << 8) | 0xFF;
        return Color.FromBytes((byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value);
    }
}

/// <summary>
/// Префаб — заготовка объекта (с детьми и компонентами) в JSON-файле.
/// Создать: Prefab.Save(объект, путь) или «Сохранить как префаб» в редакторе.
/// Использовать: var box = Content.LoadPrefab("Prefabs/box.prefab"); Instantiate(box, позиция).
/// </summary>
public sealed class Prefab
{
    internal Prefab(string name, JsonObject data)
    {
        Name = name;
        Data = data;
    }

    public string Name { get; }

    public JsonObject Data { get; }

    /// <summary>Ключ в Content ("prefab|путь").</summary>
    public string? AssetKey { get; internal set; }

    public static Prefab Load(string fullPath, string? name = null)
    {
        var data = JsonNode.Parse(File.ReadAllText(fullPath)) as JsonObject
            ?? throw new InvalidDataException($"«{fullPath}» — не префаб (ожидался JSON-объект).");
        return new Prefab(name ?? Path.GetFileNameWithoutExtension(fullPath), data);
    }

    /// <summary>Сохранить объект с детьми как префаб.</summary>
    public static void Save(GameObject gameObject, string fullPath) =>
        SceneSerializer.WriteFile(fullPath, SceneSerializer.ToJson(SceneSerializer.SavePrefab(gameObject)));

    /// <summary>Префаб из живого объекта (в памяти, без файла).</summary>
    public static Prefab FromObject(GameObject gameObject) => new(gameObject.Name, SceneSerializer.SavePrefab(gameObject));
}

/// <summary>
/// Сцена из JSON-файла (Assets/...). Логику можно добавить, унаследовавшись и переопределив OnUpdate.
///   Game.LoadScene(new FileScene("Scenes/level1.scene"));
/// </summary>
public class FileScene : Scene
{
    private readonly JsonObject? _data;

    /// <summary>Сцена из файла Assets/assetPath. null — пустая новая сцена.</summary>
    public FileScene(string? assetPath)
    {
        AssetPath = assetPath;
    }

    /// <summary>Сцена из уже прочитанного JSON (редактор: «Стоп» после «Играть»).</summary>
    public FileScene(JsonObject data, string? assetPath)
    {
        _data = data;
        AssetPath = assetPath;
    }

    /// <summary>Путь внутри Assets (для «Сохранить» в редакторе). null — сцена ещё не сохранялась.</summary>
    public string? AssetPath { get; internal set; }

    protected override void OnLoad()
    {
        var data = _data;
        if (data is null && AssetPath is not null)
        {
            string path = Content.GetPath(AssetPath);
            if (File.Exists(path))
            {
                string json;
                using (CpuProfiler.Scope("Scene.File.Read")) json = File.ReadAllText(path);
                using (CpuProfiler.Scope("Scene.File.Parse")) data = JsonNode.Parse(json) as JsonObject;
            }
            else
                Console.WriteLine($"[Scene] Файл сцены не найден: {path}");
        }
        if (data is not null)
            SceneSerializer.LoadInto(this, data);
    }
}
