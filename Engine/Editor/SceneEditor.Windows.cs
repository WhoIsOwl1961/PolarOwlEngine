using System.Numerics;
using System.Runtime.CompilerServices;
using Brutal.ImGuiApi;
using Engine.Audio;
using Engine.Components;
using Engine.Graphics;
using Engine.Physics;
using Engine.Scenes;
using Engine.Serialization;
using float2 = Brutal.Numerics.float2;
using float4 = Brutal.Numerics.float4;

namespace Engine.Editor;

public sealed partial class SceneEditor
{
    private const int HierarchyLimit = 400;

    private readonly ImInputString _filter = new(64);
    private readonly ImInputString _componentFilter = new(64);
    private readonly ImInputString _nameField = new(128);
    private readonly ImInputString _tagField = new(64);
    private readonly ImInputString _savePath = new(256);
    private readonly ImInputString _prefabPath = new(256);
    private readonly Dictionary<(Component, string), ImInputString> _textFields = new();
    private GameObject? _fieldsOwner;
    private (Component, string)? _activeText;
    private bool _openSaveAs;
    private bool _openSavePrefab;
    private bool _showStats = true;
    private bool _showAssets = true;
    private string[] _assetFiles = [];
    private double _assetsScannedAt = double.NegativeInfinity;

    private void DrawWindows()
    {
        // Окна можно пристыковывать к краям; середина остаётся прозрачной — там видна игра.
        ImGui.DockSpaceOverViewport(default, ImGui.GetMainViewport(), ImGuiDockNodeFlags.PassthruCentralNode);

        DrawMainMenu();
        DrawHierarchy();
        DrawInspector();
        if (_showAssets)
            DrawAssets();
        if (_showStats)
            DrawStats();
        DrawPopups();
    }

    // ---------- Меню ----------

    private void DrawMainMenu()
    {
        if (!ImGui.BeginMainMenuBar())
            return;

        if (ImGui.BeginMenu("Файл"u8))
        {
            if (ImGui.MenuItem("Новая сцена"u8))
                Defer(() =>
                {
                    _game.LoadScene(new FileScene((string?)null));
                    Selected = null;
                    _snapshot = null;
                    SetStatus("Новая пустая сцена. Сохрани её: Файл → Сохранить как…");
                });
            if (ImGui.BeginMenu("Открыть"u8))
            {
                bool any = false;
                foreach (string file in GetAssetFiles())
                {
                    if (!file.EndsWith(".scene", StringComparison.OrdinalIgnoreCase))
                        continue;
                    any = true;
                    if (ImGui.MenuItem(file))
                        OpenScene(file);
                }
                if (!any)
                    ImGui.TextDisabled("Сцен пока нет (*.scene в Assets)"u8);
                ImGui.EndMenu();
            }
            ImGui.Separator();
            if (ImGui.MenuItem("Сохранить"u8, "Ctrl+S"u8))
                SaveCurrentScene();
            if (ImGui.MenuItem("Сохранить как…"u8))
                _openSaveAs = true;
            ImGui.Separator();
            if (ImGui.MenuItem("Закрыть редактор"u8, "F1"u8))
                Defer(Close);
            ImGui.EndMenu();
        }

        if (ImGui.BeginMenu("Объект"u8))
        {
            bool editing = !IsPlaying;
            if (ImGui.MenuItem("Пустой"u8, ""u8, false, editing))
                Defer(() => CreateObject("Объект"));
            if (ImGui.MenuItem("Спрайт"u8, ""u8, false, editing))
                Defer(() => CreateObject("Спрайт", o => o.AddComponent(new SpriteRenderer { Texture = _game.Content.WhiteTexture })));
            if (ImGui.MenuItem("Надпись в мире"u8, ""u8, false, editing))
                Defer(() => CreateObject("Надпись", o => o.AddComponent(new TextRenderer { Text = "Текст", Pivot = new Vector2(0.5f) })));
            if (ImGui.MenuItem("Надпись UI (поверх экрана)"u8, ""u8, false, editing))
                Defer(() => CreateObject("Надпись UI", o => o.AddComponent(new TextRenderer { Text = "Текст", ScreenSpace = true })));
            ImGui.Separator();
            if (ImGui.MenuItem("Ящик с физикой"u8, ""u8, false, editing))
                Defer(() => CreateObject("Ящик", o =>
                {
                    o.AddComponent(new SpriteRenderer { Texture = _game.Content.WhiteTexture, Color = new Color(0.55f, 0.7f, 1f) });
                    o.AddComponent(new Rigidbody());
                    o.AddComponent(new BoxCollider());
                }));
            if (ImGui.MenuItem("Мяч с физикой"u8, ""u8, false, editing))
                Defer(() => CreateObject("Мяч", o =>
                {
                    o.Transform.Scale = new Vector2(0.5f);
                    o.AddComponent(new SpriteRenderer { Texture = _game.Content.CircleTexture, Color = new Color(1f, 0.6f, 0.35f) });
                    o.AddComponent(new Rigidbody());
                    o.AddComponent(new CircleCollider { Bounciness = 0.5f });
                }));
            if (ImGui.MenuItem("Стена (статичная)"u8, ""u8, false, editing))
                Defer(() => CreateObject("Стена", o =>
                {
                    o.Transform.Scale = new Vector2(10f, 1f);
                    o.AddComponent(new SpriteRenderer { Texture = _game.Content.WhiteTexture, Color = new Color(0.3f, 0.33f, 0.4f) });
                    o.AddComponent(new BoxCollider());
                }));
            ImGui.Separator();
            bool hasSelection = Selected is not null && editing;
            if (ImGui.MenuItem("Дублировать"u8, "Ctrl+D"u8, false, hasSelection) && Selected is { } duplicate)
                DuplicateObject(duplicate);
            if (ImGui.MenuItem("Удалить"u8, "Del"u8, false, hasSelection) && Selected is { } delete)
                DeleteObject(delete);
            if (ImGui.MenuItem("Сохранить как префаб…"u8, ""u8, false, Selected is not null))
                _openSavePrefab = true;
            ImGui.EndMenu();
        }

        if (ImGui.BeginMenu("Вид"u8))
        {
            bool grid = ShowGrid;
            if (ImGui.MenuItem("Сетка"u8, ""u8, ref grid))
                ShowGrid = grid;
            if (Scene is { } scene)
            {
                bool shapes = scene.HasPhysics && scene.Physics.DebugDraw;
                if (ImGui.MenuItem("Формы коллайдеров"u8, ""u8, ref shapes))
                    scene.Physics.DebugDraw = shapes;
            }
            ImGui.MenuItem("Ресурсы"u8, ""u8, ref _showAssets);
            ImGui.MenuItem("Статистика"u8, ""u8, ref _showStats);
            if (Selected is { } focus && ImGui.MenuItem("Показать выделенный"u8, "F"u8))
                FocusOn(focus);
            ImGui.EndMenu();
        }

        ImGui.Separator();
        // Управление игрой прямо в редакторе.
        if (!IsPlaying)
        {
            if (ImGui.MenuItem(_snapshot is null ? "▶ Играть"u8 : "▶ Продолжить"u8))
                Defer(Play);
        }
        else if (ImGui.MenuItem("⏸ Пауза"u8))
        {
            Defer(Pause);
        }
        if (_snapshot is not null && ImGui.MenuItem("■ Стоп"u8))
            Defer(Stop);

        ImGui.Separator();
        string sceneName = Scene switch
        {
            FileScene { AssetPath: { } path } => path,
            FileScene => "новая сцена (не сохранена)",
            { } other => other.GetType().Name + " (из кода)",
            _ => "нет сцены",
        };
        ImGui.TextDisabled(sceneName);
        if (_statusTimer > 0f && _status.Length > 0)
        {
            ImGui.Separator();
            ImGui.Text(_status);
        }
        ImGui.EndMainMenuBar();
    }

    // ---------- Иерархия ----------

    private void DrawHierarchy()
    {
        var position = new float2(8f, 32f);
        var size = new float2(280f, 460f);
        ImGui.SetNextWindowPos(in position, ImGuiCond.FirstUseEver);
        ImGui.SetNextWindowSize(in size, ImGuiCond.FirstUseEver);
        if (ImGui.Begin("Иерархия"u8) && Scene is { } scene)
        {
            if (ImGui.Button("+ Объект"u8) && !IsPlaying)
                Defer(() => CreateObject("Объект"));
            ImGui.SameLine();
            ImGui.SetNextItemWidth(-1f);
            ImGui.InputTextWithHint("##filter"u8, "поиск по имени"u8, _filter);
            ImGui.Separator();

            string filter = _filter.ToString().Trim();
            int shown = 0;
            var objects = scene.Objects;
            if (filter.Length > 0)
            {
                // Поиск — плоским списком.
                foreach (var gameObject in objects)
                {
                    if (gameObject.IsDestroyed || !gameObject.Name.Contains(filter, StringComparison.OrdinalIgnoreCase))
                        continue;
                    if (++shown > HierarchyLimit)
                        break;
                    DrawNode(gameObject, withChildren: false);
                }
            }
            else
            {
                foreach (var gameObject in objects)
                {
                    if (gameObject.IsDestroyed || gameObject.Transform.Parent is not null)
                        continue;
                    if (++shown > HierarchyLimit)
                        break;
                    DrawNode(gameObject, withChildren: true);
                }
            }
            if (shown > HierarchyLimit)
                ImGui.TextDisabled($"…показаны первые {HierarchyLimit} из {scene.ObjectCount}. Найди нужный поиском.");
        }
        ImGui.End();
    }

    private void DrawNode(GameObject gameObject, bool withChildren)
    {
        var children = gameObject.Transform.Children;
        var flags = ImGuiTreeNodeFlags.OpenOnArrow | ImGuiTreeNodeFlags.OpenOnDoubleClick | ImGuiTreeNodeFlags.SpanAvailWidth;
        if (!withChildren || children.Count == 0)
            flags |= ImGuiTreeNodeFlags.Leaf;
        if (ReferenceEquals(Selected, gameObject))
            flags |= ImGuiTreeNodeFlags.Selected;

        ImGui.PushID(RuntimeHelpers.GetHashCode(gameObject));
        bool inactive = !gameObject.IsActiveInHierarchy;
        if (inactive)
        {
            var gray = new float4(0.55f, 0.55f, 0.55f, 1f);
            ImGui.PushStyleColor(ImGuiCol.Text, in gray);
        }
        bool open = ImGui.TreeNodeEx(gameObject.Name.Length > 0 ? gameObject.Name : "(без имени)", flags);
        if (inactive)
            ImGui.PopStyleColor(1);
        if (ImGui.IsItemClicked() && !ImGui.IsItemToggledOpen())
            Selected = gameObject;

        if (ImGui.BeginPopupContextItem())
        {
            Selected = gameObject;
            if (ImGui.MenuItem("Дублировать"u8, "Ctrl+D"u8, false, !IsPlaying))
                DuplicateObject(gameObject);
            if (ImGui.MenuItem("Создать дочерний"u8, ""u8, false, !IsPlaying) && Scene is { } scene)
                Defer(() => Selected = scene.CreateGameObject("Объект", gameObject));
            if (gameObject.Transform.Parent is not null && ImGui.MenuItem("Сделать корневым"u8, ""u8, false, !IsPlaying))
                Defer(() => gameObject.Transform.SetParent(null));
            if (Selected is not null && ImGui.MenuItem("Сохранить как префаб…"u8))
                _openSavePrefab = true;
            ImGui.Separator();
            if (ImGui.MenuItem("Удалить"u8, "Del"u8, false, !IsPlaying))
                DeleteObject(gameObject);
            ImGui.EndPopup();
        }

        if (open)
        {
            if (withChildren)
            {
                for (int i = 0; i < children.Count; i++)
                {
                    var child = children[i].GameObject;
                    if (!child.IsDestroyed)
                        DrawNode(child, withChildren: true);
                }
            }
            ImGui.TreePop();
        }
        ImGui.PopID();
    }

    // ---------- Инспектор ----------

    private void DrawInspector()
    {
        var viewport = ImGui.GetMainViewport();
        var position = new float2(viewport.WorkSize.X - 368f, 32f);
        var size = new float2(360f, 640f);
        ImGui.SetNextWindowPos(in position, ImGuiCond.FirstUseEver);
        ImGui.SetNextWindowSize(in size, ImGuiCond.FirstUseEver);
        if (ImGui.Begin("Инспектор"u8))
        {
            if (Selected is not { IsDestroyed: false } gameObject)
            {
                ImGui.TextWrapped("Выбери объект: клик в сцене или в «Иерархии». Пустая сцена — меню «Объект»."u8);
            }
            else
            {
                DrawObjectHeader(gameObject);
                DrawTransform(gameObject.Transform);

                var components = gameObject.Components;
                for (int i = 0; i < components.Count; i++)
                    DrawComponent(gameObject, components[i], i);

                ImGui.Spacing();
                if (ImGui.Button("Добавить компонент"u8))
                {
                    _componentFilter.Clear();
                    ImGui.OpenPopup("add-component"u8);
                }
                DrawAddComponentPopup(gameObject);
            }
        }
        ImGui.End();
    }

    private void DrawObjectHeader(GameObject gameObject)
    {
        if (!ReferenceEquals(_fieldsOwner, gameObject))
        {
            // Выделили другой объект — поля ввода заполняем его значениями.
            _fieldsOwner = gameObject;
            _nameField.SetValue(gameObject.Name.AsSpan());
            _tagField.SetValue(gameObject.Tag.AsSpan());
            _textFields.Clear();
            _activeText = null;
        }

        bool active = gameObject.IsActive;
        if (ImGui.Checkbox("##active"u8, ref active))
            gameObject.IsActive = active;
        ImGui.SameLine();
        ImGui.SetNextItemWidth(-1f);
        if (ImGui.InputText("##name"u8, _nameField))
            gameObject.Name = _nameField.ToString();

        ImGui.SetNextItemWidth(160f);
        if (ImGui.InputTextWithHint("Тег"u8, "без тега"u8, _tagField))
            gameObject.Tag = _tagField.ToString();
        ImGui.SameLine();
        bool save = gameObject.SaveWithScene;
        if (ImGui.Checkbox("Сохранять"u8, ref save))
            gameObject.SaveWithScene = save;
        ImGui.SetItemTooltip("Сохранять объект в файл сцены. Выключи для временных объектов."u8);
    }

    private static void DrawTransform(Transform transform)
    {
        ImGui.SeparatorText("Transform"u8);
        var position = ToF2(transform.Position);
        if (ImGui.DragFloat2("Позиция"u8, ref position, 1f))
            transform.Position = FromF2(position);
        float degrees = transform.Rotation * 180f / MathF.PI;
        if (ImGui.DragFloat("Поворот°"u8, ref degrees, 0.5f))
            transform.Rotation = degrees * MathF.PI / 180f;
        var scale = ToF2(transform.Scale);
        if (ImGui.DragFloat2("Масштаб"u8, ref scale, 0.01f))
            transform.Scale = FromF2(scale);
    }

    private void DrawComponent(GameObject gameObject, Component component, int index)
    {
        ImGui.PushID(index);
        bool keep = true;
        var type = component.GetType();
        if (ImGui.CollapsingHeader(type.Name, ref keep, ImGuiTreeNodeFlags.DefaultOpen))
        {
            bool enabled = component.Enabled;
            if (ImGui.Checkbox("Включён"u8, ref enabled))
                component.Enabled = enabled;

            foreach (var property in ComponentRegistry.GetProperties(type))
            {
                try
                {
                    DrawProperty(component, property);
                }
                catch (Exception exception)
                {
                    ImGui.TextDisabled($"{property.Name}: {exception.Message}");
                }
            }
            if (component is Rigidbody rb && rb.HasBody)
                ImGui.TextDisabled($"Масса {rb.Mass:0.00} кг · скорость {rb.Velocity.Length():0} px/с{(rb.IsSleeping ? " · спит" : "")}");
            if (component is SpriteAnimator { Animations.Count: > 0 } animator)
                ImGui.TextDisabled($"Анимации: {string.Join(", ", animator.Animations.Select(a => a.Name))}");
        }
        if (!keep)
        {
            Defer(() => gameObject.RemoveComponent(component));
            SetStatus($"Компонент {type.Name} убран.");
        }
        ImGui.PopID();
    }

    private void DrawAddComponentPopup(GameObject gameObject)
    {
        if (!ImGui.BeginPopup("add-component"u8))
            return;
        ImGui.SetNextItemWidth(260f);
        ImGui.InputTextWithHint("##component-filter"u8, "поиск"u8, _componentFilter);
        string filter = _componentFilter.ToString().Trim();
        foreach (var type in ComponentRegistry.ComponentTypes)
        {
            if (filter.Length > 0 && !type.Name.Contains(filter, StringComparison.OrdinalIgnoreCase))
                continue;
            if (ImGui.Selectable(type.Name))
            {
                var componentType = type;
                Defer(() =>
                {
                    gameObject.AddComponent((Component)Activator.CreateInstance(componentType)!);
                    SetStatus($"Добавлен {componentType.Name}.");
                });
                ImGui.CloseCurrentPopup();
            }
        }
        ImGui.EndPopup();
    }

    // ---------- Свойства ----------

    private void DrawProperty(Component component, ComponentProperty property)
    {
        var type = property.Type;
        var underlying = Nullable.GetUnderlyingType(type);
        string label = property.Name;
        object? value = property.GetValue(component);

        if (underlying is not null && (underlying == typeof(RectInt) || underlying == typeof(RectF) || underlying == typeof(Color)))
        {
            // Необязательное значение: галочка «задано» + само значение.
            bool has = value is not null;
            if (ImGui.Checkbox($"##has{label}", ref has))
            {
                property.SetValue(component, has ? Activator.CreateInstance(underlying) : null);
                value = property.GetValue(component);
            }
            ImGui.SameLine();
            if (!has)
            {
                ImGui.TextDisabled($"{label}: не задано");
                return;
            }
            type = underlying;
        }

        if (type == typeof(bool))
        {
            bool v = (bool)value!;
            if (ImGui.Checkbox(label, ref v))
                property.SetValue(component, v);
        }
        else if (type == typeof(int))
        {
            int v = (int)value!;
            if (ImGui.DragInt(label, ref v, 0.2f))
                property.SetValue(component, v);
        }
        else if (type == typeof(float))
        {
            float v = (float)value!;
            if (ImGui.DragFloat(label, ref v, 0.1f))
                property.SetValue(component, v);
        }
        else if (type == typeof(double))
        {
            float v = (float)(double)value!;
            if (ImGui.DragFloat(label, ref v, 0.1f))
                property.SetValue(component, (double)v);
        }
        else if (type == typeof(string))
        {
            DrawStringProperty(component, property, (string?)value ?? "");
        }
        else if (type.IsEnum)
        {
            if (ImGui.BeginCombo(label, value?.ToString() ?? ""))
            {
                foreach (var name in Enum.GetNames(type))
                {
                    if (ImGui.Selectable(name, name == value?.ToString()))
                        property.SetValue(component, Enum.Parse(type, name));
                }
                ImGui.EndCombo();
            }
        }
        else if (type == typeof(Vector2))
        {
            var v = ToF2((Vector2)value!);
            if (ImGui.DragFloat2(label, ref v, 0.5f))
                property.SetValue(component, FromF2(v));
        }
        else if (type == typeof(Color))
        {
            var v = ToF4((Color)value!);
            if (ImGui.ColorEdit4(label, ref v))
                property.SetValue(component, FromF4(v));
        }
        else if (type == typeof(RectInt))
        {
            var r = (RectInt)value!;
            int x = r.X, y = r.Y, w = r.Width, h = r.Height;
            ImGui.Text(label);
            bool changed = ImGui.DragInt($"X##{label}", ref x) | ImGui.DragInt($"Y##{label}", ref y)
                | ImGui.DragInt($"Ширина##{label}", ref w) | ImGui.DragInt($"Высота##{label}", ref h);
            if (changed)
                property.SetValue(component, new RectInt(x, y, w, h));
        }
        else if (type == typeof(RectF))
        {
            var r = (RectF)value!;
            var position = new float2(r.X, r.Y);
            var size = new float2(r.Width, r.Height);
            ImGui.Text(label);
            bool changed = ImGui.DragFloat2($"Угол##{label}", ref position, 1f) | ImGui.DragFloat2($"Размер##{label}", ref size, 1f);
            if (changed)
                property.SetValue(component, new RectF(position.X, position.Y, size.X, size.Y));
        }
        else if (ComponentRegistry.IsAssetType(type))
        {
            DrawAssetProperty(component, property, type, value);
        }
        else if (ComponentRegistry.IsReferenceType(type))
        {
            DrawReferenceProperty(component, property, type, value);
        }
    }

    private void DrawStringProperty(Component component, ComponentProperty property, string value)
    {
        var key = (component, property.Name);
        if (!_textFields.TryGetValue(key, out var field))
        {
            field = new ImInputString(512);
            field.SetValue(value.AsSpan());
            _textFields[key] = field;
        }
        else if (_activeText != key && field.ToString() != value)
        {
            field.SetValue(value.AsSpan()); // значение поменял код — показываем новое
        }

        if (ImGui.InputText(property.Name, field))
            property.SetValue(component, field.ToString());
        if (ImGui.IsItemActive())
            _activeText = key;
        else if (_activeText == key)
            _activeText = null;
    }

    private void DrawAssetProperty(Component component, ComponentProperty property, Type type, object? value)
    {
        string preview = value switch
        {
            Texture t => t.AssetKey ?? $"текстура {t.Width}×{t.Height}",
            Font f => f.AssetKey ?? "шрифт",
            SpriteSheet s => s.AssetKey ?? "атлас",
            SoundEffect s => s.AssetKey ?? s.Name,
            _ => "(нет)",
        };
        if (!ImGui.BeginCombo(property.Name, ShortKey(preview)))
            return;

        if (ImGui.Selectable("(нет)"u8, value is null))
            property.SetValue(component, null);

        var content = _game.Content;
        IEnumerable<object> loaded = type == typeof(Texture) ? content.GetLoaded<Texture>()
            : type == typeof(Font) ? content.GetLoaded<Font>()
            : type == typeof(SpriteSheet) ? content.GetLoaded<SpriteSheet>()
            : content.GetLoaded<SoundEffect>();
        var shownKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var asset in loaded)
        {
            string? key = asset switch
            {
                Texture t => t.AssetKey,
                Font f => f.AssetKey,
                SpriteSheet s => s.AssetKey,
                SoundEffect s => s.AssetKey,
                _ => null,
            };
            if (key is null || !shownKeys.Add(key))
                continue;
            if (ImGui.Selectable(ShortKey(key), ReferenceEquals(asset, value)))
                property.SetValue(component, asset);
        }

        // Файлы из Assets, которые ещё не загружены.
        string extension = type == typeof(Texture) ? ".png" : type == typeof(SoundEffect) ? ".wav" : "";
        if (extension.Length > 0)
        {
            foreach (string file in GetAssetFiles())
            {
                if (!file.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
                    continue;
                if (shownKeys.Contains($"texture|{file}|True") || shownKeys.Contains($"texture|{file}|False") || shownKeys.Contains($"sound|{file}"))
                    continue;
                if (ImGui.Selectable($"{file}  (загрузить)"))
                {
                    object loadedAsset = type == typeof(Texture) ? content.LoadTexture(file, pixelArt: true) : content.LoadSound(file);
                    property.SetValue(component, loadedAsset);
                }
            }
        }
        ImGui.EndCombo();
    }

    private void DrawReferenceProperty(Component component, ComponentProperty property, Type type, object? value)
    {
        GameObject? current = value switch
        {
            Transform t => t.GameObject,
            GameObject g => g,
            _ => null,
        };
        if (!ImGui.BeginCombo(property.Name, current?.Name ?? "(нет)"))
            return;
        if (ImGui.Selectable("(нет)"u8, current is null))
            property.SetValue(component, null);
        if (Scene is { } scene)
        {
            int count = 0;
            foreach (var gameObject in scene.Objects)
            {
                if (gameObject.IsDestroyed || ++count > 300)
                    continue;
                ImGui.PushID(RuntimeHelpers.GetHashCode(gameObject));
                if (ImGui.Selectable(gameObject.Name, ReferenceEquals(gameObject, current)))
                    property.SetValue(component, type == typeof(Transform) ? gameObject.Transform : gameObject);
                ImGui.PopID();
            }
        }
        ImGui.EndCombo();
    }

    private static string ShortKey(string key)
    {
        // "texture|Sprites/hero.png|True" → "Sprites/hero.png"
        string[] parts = key.Split('|');
        return parts.Length >= 2 ? parts[1] : key;
    }

    // ---------- Ресурсы ----------

    private void DrawAssets()
    {
        var viewport = ImGui.GetMainViewport();
        var position = new float2(8f, viewport.WorkSize.Y - 250f);
        var size = new float2(280f, 230f);
        ImGui.SetNextWindowPos(in position, ImGuiCond.FirstUseEver);
        ImGui.SetNextWindowSize(in size, ImGuiCond.FirstUseEver);
        if (ImGui.Begin("Ресурсы"u8, ref _showAssets))
        {
            ImGui.TextDisabled("Клик: сцена — открыть, префаб и картинка — поставить в центр вида, звук — прослушать."u8);
            ImGui.Separator();
            foreach (string file in GetAssetFiles())
            {
                string extension = Path.GetExtension(file).ToLowerInvariant();
                string icon = extension switch
                {
                    ".scene" => "[сцена] ",
                    ".prefab" => "[префаб] ",
                    ".png" => "[картинка] ",
                    ".wav" => "[звук] ",
                    _ => "",
                };
                if (icon.Length == 0)
                    continue;
                if (!ImGui.Selectable(icon + file))
                    continue;
                switch (extension)
                {
                    case ".scene":
                        OpenScene(file);
                        break;
                    case ".prefab" when !IsPlaying && Scene is { } scene:
                        Defer(() =>
                        {
                            // Читаем файл заново (не из кэша Content) — вдруг префаб только что пересохранили.
                            var prefab = Prefab.Load(_game.Content.GetPath(file));
                            Selected = scene.Instantiate(prefab, scene.Camera.Position);
                        });
                        break;
                    case ".png" when !IsPlaying:
                        Defer(() => CreateObject(Path.GetFileNameWithoutExtension(file),
                            o => o.AddComponent(new SpriteRenderer { Texture = _game.Content.LoadTexture(file, pixelArt: true) })));
                        break;
                    case ".wav":
                        _game.Audio.Play(_game.Content.LoadSound(file));
                        break;
                }
            }
        }
        ImGui.End();
    }

    private string[] GetAssetFiles()
    {
        // Папку перечитываем не чаще раза в 2 секунды.
        double now = _game.Time.TotalTime;
        if (now - _assetsScannedAt < 2.0)
            return _assetFiles;
        _assetsScannedAt = now;
        string root = _game.Content.AssetsDirectory;
        if (!Directory.Exists(root))
            return _assetFiles = [];
        _assetFiles = Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
            .Select(path => Path.GetRelativePath(root, path).Replace('\\', '/'))
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        return _assetFiles;
    }

    // ---------- Статистика ----------

    private void DrawStats()
    {
        var viewport = ImGui.GetMainViewport();
        var position = new float2(viewport.WorkSize.X / 2f - 150f, viewport.WorkSize.Y - 110f);
        ImGui.SetNextWindowPos(in position, ImGuiCond.FirstUseEver);
        ImGui.SetNextWindowBgAlpha(0.75f);
        if (ImGui.Begin("Статистика"u8, ref _showStats, ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoFocusOnAppearing))
        {
            var time = _game.Time;
            ImGui.Text($"FPS {time.Fps:0} · логика {time.UpdateMs:0.0} мс · отрисовка {time.RenderMs:0.0} мс");
            if (Scene is { } scene)
            {
                ImGui.Text($"объектов {scene.ObjectCount} · спрайтов {_game.Sprites.SpritesDrawn} · вызовов {_game.Sprites.DrawCalls}");
                if (scene.HasPhysics)
                    ImGui.Text($"физика: тел {scene.Physics.BodyCount} · шаг {scene.Physics.StepMs:0.00} мс");
                ImGui.TextDisabled($"камера {scene.Camera.Position.X:0}, {scene.Camera.Position.Y:0} · зум {scene.Camera.Zoom:0.00}");
            }
        }
        ImGui.End();
    }

    // ---------- Сохранение ----------

    private void DrawPopups()
    {
        if (_openSaveAs)
        {
            _openSaveAs = false;
            _savePath.SetValue(((Scene as FileScene)?.AssetPath ?? "Scenes/new.scene").AsSpan());
            ImGui.OpenPopup("Сохранить сцену"u8);
        }
        if (_openSavePrefab && Selected is { } selected)
        {
            _openSavePrefab = false;
            _prefabPath.SetValue($"Prefabs/{SaveSystem.SanitizeName(selected.Name)}.prefab".AsSpan());
            ImGui.OpenPopup("Сохранить префаб"u8);
        }

        if (ImGui.BeginPopupModal("Сохранить сцену"u8, ImGuiWindowFlags.AlwaysAutoResize))
        {
            ImGui.Text("Путь внутри папки Assets:"u8);
            ImGui.SetNextItemWidth(360f);
            bool enter = ImGui.InputText("##scene-path"u8, _savePath, ImGuiInputTextFlags.EnterReturnsTrue);
            if (ImGui.Button("Сохранить"u8) || enter)
            {
                SaveSceneAs(_savePath.ToString());
                ImGui.CloseCurrentPopup();
            }
            ImGui.SameLine();
            if (ImGui.Button("Отмена"u8))
                ImGui.CloseCurrentPopup();
            ImGui.EndPopup();
        }

        if (ImGui.BeginPopupModal("Сохранить префаб"u8, ImGuiWindowFlags.AlwaysAutoResize))
        {
            ImGui.Text("Путь внутри папки Assets:"u8);
            ImGui.SetNextItemWidth(360f);
            bool enter = ImGui.InputText("##prefab-path"u8, _prefabPath, ImGuiInputTextFlags.EnterReturnsTrue);
            if ((ImGui.Button("Сохранить"u8) || enter) && Selected is { } prefabSource)
            {
                SavePrefab(prefabSource, _prefabPath.ToString());
                ImGui.CloseCurrentPopup();
            }
            ImGui.SameLine();
            if (ImGui.Button("Отмена"u8))
                ImGui.CloseCurrentPopup();
            ImGui.EndPopup();
        }
    }

    private void OpenScene(string relativePath) =>
        Defer(() =>
        {
            _game.LoadScene(new FileScene(relativePath));
            Selected = null;
            _snapshot = null;
            IsPlaying = false;
            SetStatus($"Открыта сцена {relativePath}.");
        });

    private void SaveCurrentScene()
    {
        if (Scene is FileScene { AssetPath: { } path })
            SaveSceneAs(path);
        else
            _openSaveAs = true;
    }

    private void SaveSceneAs(string relativePath)
    {
        if (Scene is not { } scene)
            return;
        if (_snapshot is not null)
        {
            SetStatus("Сначала нажми «Стоп»: сохраняется сцена, а не её состояние посреди игры.");
            return;
        }
        relativePath = NormalizeAssetPath(relativePath, ".scene");
        try
        {
            string json = SceneSerializer.ToJson(SceneSerializer.SaveScene(scene));
            string saved = WriteAsset(relativePath, json);
            if (scene is FileScene fileScene)
                fileScene.AssetPath = relativePath;
            _assetsScannedAt = double.NegativeInfinity;
            SetStatus($"Сцена сохранена: {saved}");
            Console.WriteLine($"[Editor] Сцена сохранена: {saved}");
        }
        catch (Exception exception)
        {
            SetStatus("Не удалось сохранить: " + exception.Message);
        }
    }

    private void SavePrefab(GameObject gameObject, string relativePath)
    {
        relativePath = NormalizeAssetPath(relativePath, ".prefab");
        try
        {
            string saved = WriteAsset(relativePath, SceneSerializer.ToJson(SceneSerializer.SavePrefab(gameObject)));
            _assetsScannedAt = double.NegativeInfinity;
            SetStatus($"Префаб сохранён: {saved}. В коде: Instantiate(Content.LoadPrefab(\"{relativePath}\"), позиция)");
        }
        catch (Exception exception)
        {
            SetStatus("Не удалось сохранить префаб: " + exception.Message);
        }
    }

    /// <summary>
    /// Записать файл в Assets рядом с игрой (чтобы сразу работал) и в Assets проекта
    /// (чтобы не пропал при следующей сборке). Возвращает путь в проекте, если он найден.
    /// </summary>
    private string WriteAsset(string relativePath, string json)
    {
        string output = Path.Combine(_game.Content.AssetsDirectory, relativePath);
        SceneSerializer.WriteFile(output, json);
        if (_game.Content.FindProjectAssetsDirectory() is { } projectAssets)
        {
            string source = Path.Combine(projectAssets, relativePath);
            SceneSerializer.WriteFile(source, json);
            return source;
        }
        return output;
    }

    private static string NormalizeAssetPath(string path, string extension)
    {
        path = path.Trim().Replace('\\', '/').TrimStart('/');
        if (path.Length == 0)
            path = "new" + extension;
        if (!path.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
            path += extension;
        // Не даём выйти из папки Assets.
        return string.Join('/', path.Split('/').Where(part => part.Length > 0 && part != ".." && part != "."));
    }
}
