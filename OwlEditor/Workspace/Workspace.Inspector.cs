using System.Numerics;
using System.Text.Json.Nodes;
using Brutal.ImGuiApi;
using Engine;
using Engine.Audio;
using Engine.Components;
using Engine.Graphics;
using Engine.Physics;
using Engine.Scenes;
using Engine.Serialization;
using float2 = Brutal.Numerics.float2;
using float4 = Brutal.Numerics.float4;

namespace OwlEditor;

internal sealed partial class Workspace
{
    private readonly ImInputString _nameField = new(128);
    private readonly ImInputString _tagField = new(64);
    private readonly ImInputString _componentFilter = new(64);
    private readonly ImInputString _newScriptName = new(64);
    private readonly Dictionary<(Component, string), ImInputString> _inspectorFields = new();
    private GameObject? _fieldsOwner;
    private (Component, string)? _activeField;
    private Dictionary<string, string>? _scriptFiles;

    private void DrawInspector()
    {
        if (!ImGui.Begin("Инспектор"u8))
        {
            ImGui.End();
            return;
        }
        if (Selected is not { IsDestroyed: false } gameObject)
        {
            DrawSceneSettings();
            ImGui.End();
            return;
        }

        if (IsPlaying)
            Gui.Colored(Gui.WarningColor, "Идёт игра: изменения пропадут после «Стоп».");
        DrawObjectHeader(gameObject);
        if (gameObject.GetComponent<Model3D>() == null && gameObject.GetComponent<SceneCamera3D>() == null)
            DrawTransform(gameObject.Transform);

        var components = gameObject.Components;
        for (int i = 0; i < components.Count; i++)
            DrawComponent(gameObject, components[i], i);
        DrawMissingComponents(gameObject);

        Gui.VSpace(6f);
        float width = MathF.Min(280f, ImGui.GetContentRegionAvail().X);
        ImGui.SetCursorPosX((ImGui.GetWindowWidth() - width) / 2f);
        if (Gui.Button("Добавить компонент", width))
        {
            _componentFilter.Clear();
            _newScriptName.Clear();
            ImGui.OpenPopup("add-component"u8);
        }
        DrawAddComponentPopup(gameObject);
        ImGui.End();
    }

    /* Ничего не выбрано — настройки самой сцены: фон и гравитация. */
    private void DrawSceneSettings()
    {
        if (ActiveScene is not { } scene)
        {
            Gui.Colored(Gui.Muted, "Сцена ещё не загружена.");
            return;
        }
        Gui.Colored(Gui.AccentText, ScenePath ?? "Новая сцена (не сохранена)");
        Gui.Colored(Gui.Muted, "Выбери объект: клик в окне «Сцена» или в «Иерархии».");
        ImGui.SeparatorText("Сцена"u8);

        var clear = Gui.F4(ActiveGame.ClearColor);
        if (ImGui.ColorEdit4("Фон"u8, ref clear))
            ActiveGame.ClearColor = Gui.ToColor(clear);

        var gravity = scene.HasPhysics ? scene.Physics.Gravity : new Vector2(0f, 980f);
        var g = Gui.F2(gravity);
        if (ImGui.DragFloat2("Гравитация"u8, ref g, 5f))
            scene.Physics.Gravity = Gui.V2(g);
        Gui.Tooltip("Пикселей в секунду за секунду. Y вниз: 980 — как на Земле при 100 px = 1 м.");

        ImGui.SeparatorText("Камера игры"u8);
        var position = Gui.F2(scene.Camera.Position);
        if (ImGui.DragFloat2("Позиция"u8, ref position, 1f))
            scene.Camera.Position = Gui.V2(position);
        float zoom = scene.Camera.Zoom;
        if (ImGui.DragFloat("Масштаб"u8, ref zoom, 0.01f, 0.05f, 20f))
            scene.Camera.Zoom = Math.Clamp(zoom, 0.05f, 20f);
        Gui.Colored(Gui.Muted, "Белая рамка в окне «Сцена» — то, что увидит игрок.");

        Gui.VSpace(8f);
        Gui.Colored(Gui.Muted, $"Объектов: {scene.ObjectCount}");
    }

    private void DrawObjectHeader(GameObject gameObject)
    {
        if (!ReferenceEquals(_fieldsOwner, gameObject))
        {
            // Выбран другой объект — поля заполняем его значениями.
            _fieldsOwner = gameObject;
            _nameField.SetValue(gameObject.Name.AsSpan());
            _tagField.SetValue(gameObject.Tag.AsSpan());
            _inspectorFields.Clear();
            _activeField = null;
        }
        else
        {
            // Имя мог поменять код или «Отменить».
            if (!ImGui.IsAnyItemActive() && _nameField.ToString() != gameObject.Name)
                _nameField.SetValue(gameObject.Name.AsSpan());
            if (!ImGui.IsAnyItemActive() && _tagField.ToString() != gameObject.Tag)
                _tagField.SetValue(gameObject.Tag.AsSpan());
        }

        bool active = gameObject.IsActive;
        if (ImGui.Checkbox("##active"u8, ref active))
            gameObject.IsActive = active;
        Gui.Tooltip("Объект включён. Выключенный не обновляется и не рисуется.");
        ImGui.SameLine();
        ImGui.SetNextItemWidth(-1f);
        if (ImGui.InputText("##name"u8, _nameField))
            gameObject.Name = _nameField.ToString();

        ImGui.SetNextItemWidth(150f);
        if (ImGui.InputTextWithHint("Тег"u8, "без тега"u8, _tagField))
            gameObject.Tag = _tagField.ToString();
        ImGui.SameLine();
        bool save = gameObject.SaveWithScene;
        if (ImGui.Checkbox("В файл сцены"u8, ref save))
            gameObject.SaveWithScene = save;
        Gui.Tooltip("Сохранять объект в файл сцены. Выключи для временных объектов.");
    }

    private static void DrawTransform(Transform transform)
    {
        if (!ImGui.CollapsingHeader("Transform"u8, ImGuiTreeNodeFlags.DefaultOpen))
            return;
        var position = Gui.F2(transform.Position);
        if (ImGui.DragFloat2("Позиция"u8, ref position, 1f))
            transform.Position = Gui.V2(position);
        float degrees = transform.Rotation * 180f / MathF.PI;
        if (ImGui.DragFloat("Поворот°"u8, ref degrees, 0.5f))
            transform.Rotation = degrees * MathF.PI / 180f;
        var scale = Gui.F2(transform.Scale);
        if (ImGui.DragFloat2("Масштаб"u8, ref scale, 0.01f))
            transform.Scale = Gui.V2(scale);
        if (transform.Parent is { } parent)
            Gui.Colored(Gui.Muted, $"Внутри «{parent.GameObject.Name}»: позиция — относительно него.");
    }

    private void DrawComponent(GameObject gameObject, Component component, int index)
    {
        ImGui.PushID(index);
        var type = component.GetType();
        bool isScript = IsProjectScript(type);
        bool keep = true;
        string title = isScript ? $"{type.Name}  (скрипт)" : type.Name;
        bool open = ImGui.CollapsingHeader(title, ref keep, ImGuiTreeNodeFlags.DefaultOpen | ImGuiTreeNodeFlags.AllowOverlap);

        if (ImGui.BeginPopupContextItem())
        {
            if (isScript && ImGui.MenuItem("Открыть скрипт"u8))
                OpenScriptFor(type);
            if (ImGui.MenuItem("Сбросить значения"u8))
                Defer(() => ResetComponent(gameObject, component));
            if (ImGui.MenuItem("Убрать компонент"u8))
                keep = false;
            ImGui.EndPopup();
        }

        if (open)
        {
            ImGui.Indent(4f);
            bool enabled = component.Enabled;
            if (ImGui.Checkbox("Включён"u8, ref enabled))
                component.Enabled = enabled;
            if (isScript)
            {
                ImGui.SameLine();
                if (ImGui.SmallButton("Открыть скрипт"u8))
                    OpenScriptFor(type);
            }

            var properties = ComponentRegistry.GetProperties(type);
            foreach (var property in properties)
            {
                try
                {
                    DrawProperty(component, property);
                }
                catch (Exception exception)
                {
                    Gui.Colored(Gui.ErrorColor, $"{property.Name}: {exception.Message}");
                }
            }
            if (properties.Count == 0 && isScript)
                Gui.Colored(Gui.Muted, "Нет настроек. Добавь в скрипт public-свойство с get и set — оно появится здесь.");

            DrawComponentInfo(component);
            ImGui.Unindent(4f);
            Gui.VSpace(2f);
        }
        if (!keep)
        {
            Defer(() =>
            {
                gameObject.RemoveComponent(component);
                CommitUndo();
            });
        }
        ImGui.PopID();
    }

    /* Подсказки к компонентам движка. */
    private void DrawComponentInfo(Component component)
    {
        switch (component)
        {
            case Rigidbody { HasBody: true } rb:
                Gui.Colored(Gui.Muted, $"Масса {rb.Mass:0.00} кг · скорость {rb.Velocity.Length():0} px/с{(rb.IsSleeping ? " · спит" : "")}");
                break;
            case BoxCollider { Size.X: <= 0f }:
                Gui.Colored(Gui.Muted, "Size = 0 — размер берётся по спрайту.");
                break;
            case CircleCollider { Radius: <= 0f }:
                Gui.Colored(Gui.Muted, "Radius = 0 — по спрайту.");
                break;
            case SpriteAnimator { Animations.Count: > 0 } animator:
                Gui.Colored(Gui.Muted, $"Анимации: {string.Join(", ", animator.Animations.Select(a => a.Name))}");
                break;
            case CameraFollow:
                Gui.Colored(Gui.Muted, "Камера игры следует за Target (пусто — за этим объектом).");
                break;
        }
    }

    /* Компоненты, чьих скриптов нет (не скомпилированы или переименованы). */
    private void DrawMissingComponents(GameObject gameObject)
    {
        if (gameObject.MissingComponents is not { Count: > 0 } missing)
            return;
        for (int i = 0; i < missing.Count; i++)
        {
            string typeName = missing[i]["type"]?.GetValue<string>() ?? "?";
            ImGui.PushID(1000 + i);
            Gui.Colored(Gui.WarningColor, $"⚠ Нет скрипта: {typeName}");
            ImGui.SameLine();
            if (ImGui.SmallButton("убрать"u8))
            {
                int index = i;
                Defer(() =>
                {
                    if (gameObject.MissingComponents is { } list && index < list.Count)
                        list.RemoveAt(index);
                    CommitUndo();
                });
            }
            Gui.Tooltip("Данные компонента сохранены. Исправь ошибки в скриптах — и он вернётся.");
            ImGui.PopID();
        }
    }

    private void DrawAddComponentPopup(GameObject gameObject)
    {
        if (!ImGui.BeginPopup("add-component"u8))
            return;
        ImGui.SetNextItemWidth(280f);
        if (ImGui.IsWindowAppearing())
            ImGui.SetKeyboardFocusHere();
        ImGui.InputTextWithHint("##component-filter"u8, "поиск"u8, _componentFilter);
        string filter = _componentFilter.ToString().Trim();

        var types = ComponentRegistry.ComponentTypes;
        bool anyScript = false;
        foreach (var type in types)
        {
            if (!IsProjectScript(type) || !Matches(type, filter))
                continue;
            if (!anyScript)
            {
                ImGui.SeparatorText("Скрипты проекта"u8);
                anyScript = true;
            }
            AddComponentItem(gameObject, type);
        }
        ImGui.SeparatorText("Движок"u8);
        foreach (var type in types)
        {
            if (IsProjectScript(type) || !Matches(type, filter))
                continue;
            AddComponentItem(gameObject, type);
        }

        ImGui.SeparatorText("Новый скрипт"u8);
        ImGui.SetNextItemWidth(200f);
        bool enter = ImGui.InputTextWithHint("##new-script"u8, "ИмяСкрипта"u8, _newScriptName, ImGuiInputTextFlags.EnterReturnsTrue);
        ImGui.SameLine();
        if ((ImGui.Button("Создать"u8) || enter) && !IsPlaying)
        {
            string name = _newScriptName.ToString().Trim();
            if (CreateScript(name, open: true))
            {
                _pendingScriptComponent = ($"{AssemblyName}.{name}", IndexOf(gameObject));
                ImGui.CloseCurrentPopup();
            }
        }
        Gui.Tooltip($"Создаст Scripts/Имя{Language.Extension}, откроет его и добавит на объект после компиляции.");
        ImGui.EndPopup();

        static bool Matches(Type type, string filter) =>
            filter.Length == 0 || type.Name.Contains(filter, StringComparison.OrdinalIgnoreCase);
    }

    private void AddComponentItem(GameObject gameObject, Type type)
    {
        if (!ImGui.Selectable(type.Name))
            return;
        var componentType = type;
        Defer(() =>
        {
            gameObject.AddComponent((Component)Activator.CreateInstance(componentType)!);
            CommitUndo();
        });
        ImGui.CloseCurrentPopup();
    }

    private void ResetComponent(GameObject gameObject, Component component)
    {
        if (ComponentRegistry.GetDefaultInstance(component.GetType()) is not { } defaults)
            return;
        foreach (var property in ComponentRegistry.GetProperties(component.GetType()))
        {
            try
            {
                property.SetValue(component, property.GetValue(defaults));
            }
            catch (Exception)
            {
                // свойство без значения по умолчанию — пропускаем
            }
        }
        _inspectorFields.Clear();
        CommitUndo();
    }

    // ---------- Свойства ----------

    private void DrawProperty(Component component, ComponentProperty property)
    {
        var type = property.Type;
        var underlying = Nullable.GetUnderlyingType(type);
        string label = property.Name;
        if (component is Model3D model && label == nameof(Model3D.AdaptiveLod))
        {
            if (model.Shape != Primitive3D.Sphere) return;
            bool adaptive = model.AdaptiveLod;
            if (ImGui.Checkbox("Адаптивный LOD"u8, ref adaptive)) model.AdaptiveLod = adaptive;
            Gui.Tooltip("Пять уровней по размеру на экране. При диаметре меньше 3 пикселей круглая сфера рисуется двумя треугольниками.");
            return;
        }
        object? value = property.GetValue(component);

        if (underlying is not null && (underlying == typeof(RectInt) || underlying == typeof(RectF) || underlying == typeof(Color)
            || underlying == typeof(Vector2) || underlying == typeof(int) || underlying == typeof(float)))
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
                Gui.Colored(Gui.Muted, $"{label}: не задано");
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
                    {
                        property.SetValue(component, Enum.Parse(type, name));
                        CommitUndo();
                    }
                }
                ImGui.EndCombo();
            }
        }
        else if (type == typeof(Vector3))
        {
            var p = (Vector3)value!;
            var xyz = new Brutal.Numerics.float3(p.X,p.Y,p.Z);
            if (ImGui.DragFloat3(label, ref xyz, property.Name == "Rotation" ? .5f : .025f))
                property.SetValue(component, new Vector3(xyz.X,xyz.Y,xyz.Z));
        }
        else if (type == typeof(Vector2))
        {
            var v = Gui.F2((Vector2)value!);
            if (ImGui.DragFloat2(label, ref v, 0.5f))
                property.SetValue(component, Gui.V2(v));
        }
        else if (type == typeof(Color))
        {
            var v = Gui.F4((Color)value!);
            if (ImGui.ColorEdit4(label, ref v))
                property.SetValue(component, Gui.ToColor(v));
        }
        else if (type == typeof(RectInt))
        {
            var r = (RectInt)value!;
            int x = r.X, y = r.Y, w = r.Width, h = r.Height;
            ImGui.Text(label);
            ImGui.Indent(10f);
            bool changed = ImGui.DragInt($"X##{label}", ref x) | ImGui.DragInt($"Y##{label}", ref y)
                | ImGui.DragInt($"Ширина##{label}", ref w) | ImGui.DragInt($"Высота##{label}", ref h);
            ImGui.Unindent(10f);
            if (changed)
                property.SetValue(component, new RectInt(x, y, w, h));
        }
        else if (type == typeof(RectF))
        {
            var r = (RectF)value!;
            var position = new float2(r.X, r.Y);
            var size = new float2(r.Width, r.Height);
            ImGui.Text(label);
            ImGui.Indent(10f);
            bool changed = ImGui.DragFloat2($"Угол##{label}", ref position, 1f) | ImGui.DragFloat2($"Размер##{label}", ref size, 1f);
            ImGui.Unindent(10f);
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
        if (!_inspectorFields.TryGetValue(key, out var field))
        {
            field = new ImInputString(1024);
            field.SetValue(value.AsSpan());
            _inspectorFields[key] = field;
        }
        else if (_activeField != key && field.ToString() != value)
        {
            field.SetValue(value.AsSpan()); // значение поменял код — показываем новое
        }

        bool multiline = value.Contains('\n') || property.Name is "Text";
        bool changed;
        if (multiline)
        {
            var size = new float2(-1f, ImGui.GetTextLineHeight() * 3.2f);
            ImGui.Text(property.Name);
            changed = ImGui.InputTextMultiline($"##{property.Name}", field, in size);
        }
        else
        {
            changed = ImGui.InputText(property.Name, field);
        }
        if (changed)
            property.SetValue(component, field.ToString());
        if (ImGui.IsItemActive())
            _activeField = key;
        else if (_activeField == key)
            _activeField = null;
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

        // Превью картинки слева от поля.
        if (value is Texture previewTexture && previewTexture.Width > 0)
        {
            Gui.Thumbnail(previewTexture, 32f);
            ImGui.SameLine();
        }

        bool open = ImGui.BeginCombo(property.Name, ShortKey(preview));
        // Можно бросить файл из окна «Проект» прямо на поле.
        if (ImGui.BeginDragDropTarget())
        {
            if (!ImGui.AcceptDragDropPayload("OWL_ASSET"u8).IsNull() && _draggedAsset is { } dropped)
            {
                object? asset = LoadAssetFor(type, dropped);
                if (asset is not null)
                {
                    property.SetValue(component, asset);
                    CommitUndo();
                }
            }
            ImGui.EndDragDropTarget();
        }
        if (!open)
            return;

        if (ImGui.Selectable("(нет)"u8, value is null))
        {
            property.SetValue(component, null);
            CommitUndo();
        }

        var content = ActiveGame.Content;
        // Встроенные заготовки.
        if (type == typeof(Texture))
        {
            if (ImGui.Selectable("Белый квадрат (встроенный)"u8, ReferenceEquals(value, content.WhiteTexture)))
                SetAsset(content.WhiteTexture);
            if (ImGui.Selectable("Круг (встроенный)"u8, ReferenceEquals(value, content.CircleTexture)))
                SetAsset(content.CircleTexture);
        }
        else if (type == typeof(Font))
        {
            if (ImGui.Selectable("Встроенный 20 px"u8, ReferenceEquals(value, content.DefaultFont)))
                SetAsset(content.DefaultFont);
            if (ImGui.Selectable("Встроенный 40 px"u8, ReferenceEquals(value, content.DefaultFontLarge)))
                SetAsset(content.DefaultFontLarge);
        }

        // Файлы из Assets.
        string[] extensions = type == typeof(Texture) || type == typeof(SpriteSheet) ? [".png", ".jpg", ".jpeg", ".bmp", ".tga"]
            : type == typeof(SoundEffect) ? [".wav"]
            : type == typeof(Font) ? [".json"]
            : [];
        if (extensions.Length > 0 && type != typeof(SpriteSheet))
        {
            ImGui.Separator();
            foreach (string file in GetAllAssetFiles())
            {
                if (!extensions.Any(e => file.EndsWith(e, StringComparison.OrdinalIgnoreCase)))
                    continue;
                bool current = value is not null && ShortKey(preview) == file;
                if (ImGui.Selectable(file, current))
                {
                    if (LoadAssetFor(type, Path.Combine(AssetsDir, file)) is { } asset)
                        SetAsset(asset);
                }
            }
        }
        else if (type == typeof(SpriteSheet))
        {
            Gui.Colored(Gui.Muted, "Атлас задаётся в коде: Content.LoadSpriteSheet(...)");
        }
        ImGui.EndCombo();

        void SetAsset(object asset)
        {
            property.SetValue(component, asset);
            CommitUndo();
        }
    }

    /* Загрузить файл как ресурс нужного типа (через Content — с кэшем и ключом для сцены). */
    private object? LoadAssetFor(Type type, string fullPath)
    {
        string relative = ToAssetPath(fullPath);
        var content = ActiveGame.Content;
        try
        {
            if (type == typeof(Texture))
                return content.LoadTexture(relative, pixelArt: Project.PixelArt);
            if (type == typeof(SoundEffect))
                return content.LoadSound(relative);
            if (type == typeof(Font))
                return content.LoadFont(relative);
        }
        catch (Exception exception)
        {
            EditorLog.Error($"Не удалось загрузить «{relative}»: {exception.Message}");
        }
        return null;
    }

    private void DrawReferenceProperty(Component component, ComponentProperty property, Type type, object? value)
    {
        GameObject? current = value switch
        {
            Transform t => t.GameObject,
            GameObject g => g,
            _ => null,
        };
        bool open = ImGui.BeginCombo(property.Name, current?.Name ?? "(нет)");
        // Объект можно бросить из «Иерархии» на поле.
        if (ImGui.BeginDragDropTarget())
        {
            if (!ImGui.AcceptDragDropPayload("OWL_OBJECT"u8).IsNull() && _draggedObject is { } dropped)
            {
                property.SetValue(component, type == typeof(Transform) ? dropped.Transform : dropped);
                CommitUndo();
            }
            ImGui.EndDragDropTarget();
        }
        if (!open)
            return;
        if (ImGui.Selectable("(нет)"u8, current is null))
        {
            property.SetValue(component, null);
            CommitUndo();
        }
        if (ActiveScene is { } scene)
        {
            int count = 0;
            foreach (var gameObject in scene.Objects)
            {
                if (gameObject.IsDestroyed || ++count > 400)
                    continue;
                ImGui.PushID(System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(gameObject));
                if (ImGui.Selectable(gameObject.Name, ReferenceEquals(gameObject, current)))
                {
                    property.SetValue(component, type == typeof(Transform) ? gameObject.Transform : gameObject);
                    CommitUndo();
                }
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

    // ---------- Скрипты проекта ----------

    private bool IsProjectScript(Type type) =>
        _scripts.Assembly is { } assembly && ReferenceEquals(type.Assembly, assembly);

    /* Открыть файл скрипта с этим классом (ищется в папке проекта). */
    private void OpenScriptFor(Type type)
    {
        _scriptFiles ??= FindScriptFiles();
        if (_scriptFiles.TryGetValue(type.Name, out var file))
            Shell.Open(file);
        else
            EditorLog.Warning($"Не нашёл файл со скриптом {type.Name} в папке проекта.");
    }

    /* Класс → файл .cs, где он объявлен. */
    private Dictionary<string, string> FindScriptFiles()
    {
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        try
        {
            if (Language != ScriptLanguage.Default)
                foreach (string script in Directory.EnumerateFiles(ScriptsDir, "*" + Language.Extension, SearchOption.AllDirectories))
                    result.TryAdd(Path.GetFileNameWithoutExtension(script), script);
            foreach (string file in Directory.EnumerateFiles(ProjectDir, "*.cs", SearchOption.AllDirectories))
            {
                string relative = Path.GetRelativePath(ProjectDir, file);
                if (relative.StartsWith("bin", StringComparison.OrdinalIgnoreCase) || relative.StartsWith("obj", StringComparison.OrdinalIgnoreCase)
                    || relative.StartsWith("Build", StringComparison.OrdinalIgnoreCase))
                    continue;
                foreach (System.Text.RegularExpressions.Match match in
                         System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(file), @"\bclass\s+([A-Za-z_][A-Za-z0-9_]*)"))
                    result.TryAdd(match.Groups[1].Value, file);
            }
        }
        catch (Exception)
        {
        }
        return result;
    }

    /* Создать скрипт-компонент в папке Scripts. open — открыть файл в редакторе кода. */
    private bool CreateScript(string name, bool open, string? folder = null)
    {
        if (!System.Text.RegularExpressions.Regex.IsMatch(name, "^[A-Za-z_][A-Za-z0-9_]*$"))
        {
            EditorLog.Warning("Имя скрипта — латиница, цифры и _, без пробелов и не с цифры. Например: EnemyAI.");
            return false;
        }
        folder ??= ScriptsDir;
        string path = Path.Combine(folder, name + Language.Extension);
        if (File.Exists(path) || (Language != ScriptLanguage.Default && Directory.EnumerateFiles(ScriptsDir, name + Language.Extension, SearchOption.AllDirectories).Any()))
        {
            EditorLog.Warning($"Скрипт {name}{Language.Extension} уже есть.");
            return false;
        }
        Directory.CreateDirectory(folder);
        string text = Language == ScriptLanguage.Default
            ? ScriptLanguage.NativeScript(AssemblyName, name, 90, rotate: false)
            : Language.NewScript(name);
        File.WriteAllText(path, text.ReplaceLineEndings("\r\n"), new System.Text.UTF8Encoding(Language == ScriptLanguage.Default));
        EditorLog.Info($"Создан скрипт Scripts/{name}{Language.Extension} — компилирую…");
        RefreshBrowser();
        _scriptsChanged = true;
        _scriptsChangedAt = 0;
        if (open)
            Shell.Open(path);
        return true;
    }
}
