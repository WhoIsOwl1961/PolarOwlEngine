using System.Numerics;
using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using Brutal.ImGuiApi;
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
    private const int HierarchyLimit = 500;

    private readonly ImInputString _hierarchyFilter = new(64);
    private GameObject? _draggedObject;
    private string? _clipboard;

    private void DrawHierarchy()
    {
        if (!ImGui.Begin("Иерархия"u8))
        {
            ImGui.End();
            return;
        }
        if (ActiveScene is not { } scene)
        {
            Gui.Colored(Gui.Muted, "Сцена ещё не загружена.");
            ImGui.End();
            return;
        }

        if (ImGui.Button("+"u8))
            ImGui.OpenPopup("create-object"u8);
        Gui.Tooltip("Создать объект");
        if (ImGui.BeginPopup("create-object"u8))
        {
            DrawCreateMenu();
            ImGui.EndPopup();
        }
        ImGui.SameLine();
        ImGui.SetNextItemWidth(-1f);
        ImGui.InputTextWithHint("##filter"u8, "поиск по имени"u8, _hierarchyFilter);
        if (IsPlaying)
            Gui.Colored(Gui.WarningColor, "Идёт игра: правки не сохранятся.");
        ImGui.Separator();

        float2? childSize = new float2(0f, 0f);
        if (ImGui.BeginChild("##tree"u8, in childSize, ImGuiChildFlags.None, ImGuiWindowFlags.None))
        {
            string filter = _hierarchyFilter.ToString().Trim();
            int shown = 0;
            var objects = scene.Objects;
            foreach (var gameObject in objects)
            {
                if (gameObject.IsDestroyed)
                    continue;
                if (filter.Length > 0)
                {
                    if (!gameObject.Name.Contains(filter, StringComparison.OrdinalIgnoreCase))
                        continue;
                }
                else if (gameObject.Transform.Parent is not null)
                {
                    continue;
                }
                if (++shown > HierarchyLimit)
                    break;
                DrawNode(gameObject, withChildren: filter.Length == 0);
            }
            if (shown > HierarchyLimit)
                Gui.Colored(Gui.Muted, $"…показаны первые {HierarchyLimit} из {scene.ObjectCount}. Найди нужный поиском.");
            if (shown == 0 && filter.Length == 0)
                Gui.Colored(Gui.Muted, "Пусто. «+» или ПКМ — создать объект.");

            // Свободное место внизу: бросить объект сюда — сделать корневым; ПКМ — меню создания.
            var rest = ImGui.GetContentRegionAvail();
            var dropSize = new float2(MathF.Max(1f, rest.X), MathF.Max(40f, rest.Y));
            ImGui.InvisibleButton("##hierarchy-empty"u8, in dropSize);
            if (ImGui.IsItemClicked(ImGuiMouseButton.Left))
                Selected = null;
            if (ImGui.BeginDragDropTarget())
            {
                if (!ImGui.AcceptDragDropPayload("OWL_OBJECT"u8).IsNull() && _draggedObject is { } dropped)
                    Defer(() => Reparent(dropped, null));
                if (!ImGui.AcceptDragDropPayload("OWL_ASSET"u8).IsNull() && _draggedAsset is { } asset)
                    Defer(() => DropAssetIntoScene(asset, _sceneCamera.Position));
                ImGui.EndDragDropTarget();
            }
            if (ImGui.BeginPopupContextItem("hierarchy-context"u8))
            {
                DrawCreateMenu();
                ImGui.EndPopup();
            }
        }
        ImGui.EndChild();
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
        bool missing = gameObject.MissingComponents is { Count: > 0 };
        if (inactive || missing)
        {
            var color = missing ? Gui.WarningColor : new float4(0.55f, 0.55f, 0.55f, 1f);
            ImGui.PushStyleColor(ImGuiCol.Text, in color);
        }
        string label = gameObject.Name.Length > 0 ? gameObject.Name : "(без имени)";
        bool open = ImGui.TreeNodeEx(label, flags);
        if (inactive || missing)
            ImGui.PopStyleColor(1);
        if (ImGui.IsItemClicked() && !ImGui.IsItemToggledOpen())
            Selected = gameObject;
        if (ImGui.IsItemHovered() && ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left))
        {
            Selected = gameObject;
            FocusOnSelected();
        }

        // Перетаскивание: бросить на другой объект — вложить в него.
        if (ImGui.BeginDragDropSource())
        {
            _draggedObject = gameObject;
            ImGui.SetDragDropPayload("OWL_OBJECT"u8, default, 0);
            ImGui.Text(label);
            ImGui.EndDragDropSource();
        }
        if (ImGui.BeginDragDropTarget())
        {
            if (!ImGui.AcceptDragDropPayload("OWL_OBJECT"u8).IsNull() && _draggedObject is { } dropped)
                Defer(() => Reparent(dropped, gameObject));
            ImGui.EndDragDropTarget();
        }

        if (ImGui.BeginPopupContextItem())
        {
            Selected = gameObject;
            DrawObjectMenu(gameObject);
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

    /// <summary>Действия с объектом (контекстное меню и меню «Правка»).</summary>
    private void DrawObjectMenu(GameObject gameObject)
    {
        if (ImGui.MenuItem("Дублировать"u8, "Ctrl+D"u8))
            DuplicateObject(gameObject);
        if (ImGui.MenuItem("Копировать"u8, "Ctrl+C"u8))
            CopyObject(gameObject);
        if (ImGui.MenuItem("Вставить"u8, "Ctrl+V"u8, false, _clipboard is not null))
            PasteObject();
        if (ImGui.MenuItem("Создать дочерний"u8))
            Defer(() =>
            {
                var child = ActiveScene?.CreateGameObject("Объект", gameObject);
                if (child is not null)
                {
                    Selected = child;
                    CommitUndo();
                }
            });
        if (gameObject.Transform.Parent is not null && ImGui.MenuItem("Сделать корневым"u8))
            Defer(() => Reparent(gameObject, null));
        if (ImGui.MenuItem("Показать в окне «Сцена»"u8, "F"u8))
        {
            Selected = gameObject;
            FocusOnSelected();
        }
        if (ImGui.MenuItem("Сохранить как префаб…"u8, ""u8, false, !IsPlaying))
            OpenSavePrefab(gameObject);
        ImGui.Separator();
        if (ImGui.MenuItem("Удалить"u8, "Del"u8))
            DeleteObject(gameObject);
    }

    /// <summary>Меню «создать объект» (кнопка «+», ПКМ в иерархии, меню «Объект»).</summary>
    private void DrawCreateMenu()
    {
        if (ImGui.BeginMenu("3D"u8))
        {
            foreach (var shape in Enum.GetValues<Primitive3D>())
                if (ImGui.MenuItem(shape.ToString()))
                    Defer(() => Add3D(shape));
            if (ImGui.MenuItem("Камера 3D"u8))
                Defer(CameraFromView);
            ImGui.EndMenu();
        }
        if (ImGui.MenuItem("Пустой объект"u8))
            Defer(() => CreateObject("Объект"));
        ImGui.Separator();
        if (ImGui.MenuItem("Спрайт (квадрат)"u8))
            Defer(() => CreateObject("Спрайт", o => o.AddComponent(new SpriteRenderer { Texture = ActiveGame.Content.WhiteTexture })));
        if (ImGui.MenuItem("Спрайт (круг)"u8))
            Defer(() => CreateObject("Круг", o => o.AddComponent(new SpriteRenderer { Texture = ActiveGame.Content.CircleTexture })));
        if (ImGui.MenuItem("Надпись в мире"u8))
            Defer(() => CreateObject("Надпись", o => o.AddComponent(new TextRenderer { Text = "Текст", Pivot = new Vector2(0.5f) })));
        if (ImGui.MenuItem("Надпись интерфейса (поверх экрана)"u8))
            Defer(() => CreateObject("Надпись UI", o => o.AddComponent(new TextRenderer { Text = "Текст", ScreenSpace = true }), screenSpace: true));
        ImGui.Separator();
        if (ImGui.MenuItem("Ящик с физикой"u8))
            Defer(() => CreateObject("Ящик", o =>
            {
                o.AddComponent(new SpriteRenderer { Texture = ActiveGame.Content.WhiteTexture, Color = new Color(0.55f, 0.7f, 1f) });
                o.AddComponent(new Rigidbody());
                o.AddComponent(new BoxCollider());
            }));
        if (ImGui.MenuItem("Мяч с физикой"u8))
            Defer(() => CreateObject("Мяч", o =>
            {
                o.Transform.Scale = new Vector2(0.5f);
                o.AddComponent(new SpriteRenderer { Texture = ActiveGame.Content.CircleTexture, Color = new Color(1f, 0.6f, 0.35f) });
                o.AddComponent(new Rigidbody());
                o.AddComponent(new CircleCollider { Bounciness = 0.5f });
            }));
        if (ImGui.MenuItem("Платформа (статичная)"u8))
            Defer(() => CreateObject("Платформа", o =>
            {
                o.Transform.Scale = new Vector2(8f, 1f);
                o.AddComponent(new SpriteRenderer { Texture = ActiveGame.Content.WhiteTexture, Color = new Color(0.33f, 0.37f, 0.46f) });
                o.AddComponent(new BoxCollider());
            }));
        if (ImGui.MenuItem("Триггер (зона)"u8))
            Defer(() => CreateObject("Триггер", o =>
            {
                o.Transform.Scale = new Vector2(4f, 4f);
                o.AddComponent(new BoxCollider { IsTrigger = true });
            }));
        ImGui.Separator();
        if (ImGui.MenuItem("Камера следует за выделенным"u8, ""u8, false, Selected is not null))
            Defer(() =>
            {
                if (Selected is { } target && target.GetComponent<CameraFollow>() is null)
                {
                    target.AddComponent(new CameraFollow());
                    CommitUndo();
                    EditorLog.Info($"CameraFollow добавлен на «{target.Name}»: камера игры будет следовать за ним.");
                }
            });
    }

    // ---------- Действия с объектами ----------

    private GameObject? CreateObject(string name, Action<GameObject>? setup = null, bool screenSpace = false)
    {
        if (ActiveScene is not { } scene)
            return null;
        var gameObject = scene.CreateGameObject(name);
        gameObject.Transform.Position = screenSpace ? new Vector2(40f, 40f) : SnapToPixel(_sceneCamera.Position);
        setup?.Invoke(gameObject);
        Selected = gameObject;
        _focusSceneView = !IsPlaying;
        CommitUndo();
        return gameObject;
    }

    private static Vector2 SnapToPixel(Vector2 v) => new(MathF.Round(v.X), MathF.Round(v.Y));

    private void DeleteObject(GameObject gameObject) =>
        Defer(() =>
        {
            gameObject.Destroy();
            if (ReferenceEquals(Selected, gameObject))
                Selected = null;
            if (!IsPlaying)
                EditScene?.EditorFlush();
            CommitUndo();
        });

    private void DuplicateObject(GameObject gameObject)
    {
        if (ActiveScene is not { } scene)
            return;
        Defer(() =>
        {
            var data = SceneSerializer.Clone(SceneSerializer.SavePrefab(gameObject));
            var copy = SceneSerializer.Instantiate(scene, data, gameObject.Transform.Position + new Vector2(16f, 16f),
                gameObject.Transform.Parent?.GameObject);
            if (copy is null)
                return;
            if (copy.GetComponent<Model3D>() is { } model) model.Position += Vector3.UnitX;
            copy.Name = gameObject.Name;
            Selected = copy;
            CommitUndo();
        });
    }

    private void CopyObject(GameObject gameObject)
    {
        _clipboard = SceneSerializer.ToJson(SceneSerializer.SavePrefab(gameObject));
        EditorLog.Info($"«{gameObject.Name}» скопирован.");
    }

    private void PasteObject()
    {
        if (_clipboard is not { } json || ActiveScene is not { } scene)
            return;
        Defer(() =>
        {
            if (JsonNode.Parse(json) is not JsonObject data)
                return;
            var copy = SceneSerializer.Instantiate(scene, data, SnapToPixel(_sceneCamera.Position));
            if (copy is not null)
            {
                Selected = copy;
                CommitUndo();
            }
        });
    }

    /// <summary>Вложить объект в другой (или сделать корневым). Объект остаётся на месте в мире.</summary>
    private void Reparent(GameObject child, GameObject? parent)
    {
        if (ReferenceEquals(child, parent) || child.IsDestroyed)
            return;
        // Нельзя вложить объект в его же потомка — получилась бы петля.
        for (var t = parent?.Transform; t is not null; t = t.Parent)
        {
            if (ReferenceEquals(t.GameObject, child))
            {
                EditorLog.Warning("Нельзя вложить объект в его собственного потомка.");
                return;
            }
        }
        child.Transform.SetParent(parent?.Transform, keepWorldPosition: true);
        Selected = child;
        CommitUndo();
    }

    /// <summary>Бросили файл из окна «Проект» в сцену: картинка — спрайт, префаб — копия, сцена — открыть.</summary>
    private void DropAssetIntoScene(string fullPath, Vector2 world)
    {
        if (ActiveScene is not { } scene)
            return;
        string relative = ToAssetPath(fullPath);
        string extension = Path.GetExtension(fullPath).ToLowerInvariant();
        switch (extension)
        {
            case ".png" or ".jpg" or ".jpeg" or ".bmp" or ".tga":
            {
                var texture = ActiveGame.Content.LoadTexture(relative, pixelArt: Project.PixelArt);
                var gameObject = scene.CreateGameObject(Path.GetFileNameWithoutExtension(fullPath));
                gameObject.Transform.Position = SnapToPixel(world);
                gameObject.AddComponent(new SpriteRenderer { Texture = texture });
                Selected = gameObject;
                CommitUndo();
                break;
            }
            case ".prefab":
            {
                var prefab = Prefab.Load(fullPath); // свежий файл, не из кэша
                var copy = SceneSerializer.Instantiate(scene, prefab.Data, SnapToPixel(world));
                if (copy is not null)
                {
                    Selected = copy;
                    CommitUndo();
                }
                break;
            }
            case ".scene":
                OpenScene(relative);
                break;
            default:
                EditorLog.Info("Этот файл нельзя поставить на сцену: " + Path.GetFileName(fullPath));
                break;
        }
    }
}
