#nullable disable
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Sandbox.UnityPort;

// Проверка интерфейса и анимаций Unity из кода: Canvas + CanvasScaler, Image (9-slice), Text, TextMeshProUGUI,
// Button, Slider, Toggle, VerticalLayoutGroup, IPointerClickHandler; Animator с контроллером из кода,
// Animation (старая система) с покадровой анимацией спрайтов из Texture2D.

/// <summary>Панель интерфейса справа и анимированные объекты.</summary>
public sealed class UnityUiDemo : MonoBehaviour
{
    private TextMeshProUGUI _counter;
    private Animator _starAnimator;
    private int _presses;

    private void Start()
    {
        var atlas = Resources.Load<Texture2D>("unity_atlas");
        var panelSprite = Sprite.Create(atlas, new Rect(0f, 16f, 48f, 48f), new Vector2(0.5f, 0.5f), 100f, 0,
            SpriteMeshType.FullRect, new Vector4(12f, 12f, 12f, 12f));
        var starSprite = Sprite.Create(atlas, new Rect(64f, 32f, 32f, 32f), new Vector2(0.5f, 0.5f), 100f);

        BuildUi(panelSprite);
        BuildAnimatedStar(starSprite);
        BuildCoin();
    }

    // ---------- Интерфейс ----------

    private void BuildUi(Sprite panelSprite)
    {
        var canvasObject = new GameObject("Canvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        var canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 10;
        var scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1280f, 720f);
        scaler.matchWidthOrHeight = 0.5f;

        // Панель справа сверху: якорь в правый верхний угол.
        var panel = CreateUi("Panel", canvasObject.transform);
        panel.anchorMin = panel.anchorMax = new Vector2(1f, 1f);
        panel.pivot = new Vector2(1f, 1f);
        panel.anchoredPosition = new Vector2(-20f, -20f);
        panel.sizeDelta = new Vector2(300f, 330f);
        var panelImage = panel.gameObject.AddComponent<Image>();
        panelImage.sprite = panelSprite;
        panelImage.type = Image.Type.Sliced;
        panelImage.color = new Color(1f, 1f, 1f, 0.92f);
        var layout = panel.gameObject.AddComponent<VerticalLayoutGroup>();
        layout.padding = new RectOffset(20, 20, 18, 18);
        layout.spacing = 10f;
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = false;

        var title = CreateUi("Title", panel).gameObject.AddComponent<Text>();
        title.text = "Интерфейс Unity";
        title.fontSize = 24;
        title.color = Color.white;
        title.alignment = TextAnchor.MiddleCenter;

        _counter = CreateUi("Counter", panel).gameObject.AddComponent<TextMeshProUGUI>();
        _counter.fontSize = 20f;
        _counter.alignment = TextAlignmentOptions.Center;
        _counter.color = new Color32(255, 214, 102, 255);
        _counter.SetText("Нажатий: {0}", 0f);

        var button = CreateButton(panel, panelSprite, "Крутить звезду");
        button.onClick.AddListener(OnButton);

        var sliderLabel = CreateUi("SliderLabel", panel).gameObject.AddComponent<Text>();
        sliderLabel.text = "Скорость вращения";
        sliderLabel.fontSize = 16;
        sliderLabel.color = new Color(0.85f, 0.85f, 0.95f);
        sliderLabel.alignment = TextAnchor.MiddleLeft;

        var slider = CreateSlider(panel);
        slider.onValueChanged.AddListener(value =>
        {
            foreach (var spinner in FindObjectsOfType<Spinner>())
                spinner.degreesPerSecond = value;
        });

        var toggle = CreateToggle(panel, "Время идёт (timeScale)");
        toggle.onValueChanged.AddListener(on => Time.timeScale = on ? 1f : 0f);

        Debug.Log("[UnityUiDemo] Canvas готов: кнопка, ползунок, переключатель");
    }

    private void OnButton()
    {
        _presses++;
        _counter.SetText("Нажатий: {0}", _presses);
        _starAnimator.SetTrigger("Spin");
    }

    private static RectTransform CreateUi(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        var rect = go.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        go.AddComponent<LayoutElement>().preferredHeight = 34f;
        return rect;
    }

    private static Button CreateButton(Transform parent, Sprite sprite, string label)
    {
        var rect = CreateUi("Button", parent);
        rect.GetComponent<LayoutElement>().preferredHeight = 48f;
        var image = rect.gameObject.AddComponent<Image>();
        image.sprite = sprite;
        image.type = Image.Type.Sliced;
        image.color = new Color(0.55f, 0.75f, 1f);
        var button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        var colors = button.colors;
        colors.highlightedColor = new Color(1.15f, 1.15f, 1.15f);
        colors.pressedColor = new Color(0.7f, 0.7f, 0.7f);
        button.colors = colors;

        var text = new GameObject("Text", typeof(RectTransform)).AddComponent<Text>();
        text.rectTransform.SetParent(rect, false);
        text.rectTransform.anchorMin = Vector2.zero;
        text.rectTransform.anchorMax = Vector2.one;
        text.rectTransform.sizeDelta = Vector2.zero;
        text.text = label;
        text.fontSize = 18;
        text.color = Color.white;
        text.alignment = TextAnchor.MiddleCenter;
        text.raycastTarget = false;
        return button;
    }

    private static Slider CreateSlider(Transform parent)
    {
        var rect = CreateUi("Slider", parent);
        rect.GetComponent<LayoutElement>().preferredHeight = 24f;
        var background = rect.gameObject.AddComponent<Image>();
        background.color = new Color(0.15f, 0.12f, 0.25f);

        var fill = CreateStretch("Fill", rect, new Color(1f, 0.8f, 0.3f));
        var handle = new GameObject("Handle", typeof(RectTransform)).GetComponent<RectTransform>();
        handle.SetParent(rect, false);
        handle.sizeDelta = new Vector2(14f, 0f);
        handle.gameObject.AddComponent<Image>().color = Color.white;

        var slider = rect.gameObject.AddComponent<Slider>();
        slider.targetGraphic = handle.GetComponent<Image>();
        slider.fillRect = fill;
        slider.handleRect = handle;
        slider.minValue = -360f;
        slider.maxValue = 360f;
        slider.value = 90f;
        return slider;
    }

    private static Toggle CreateToggle(Transform parent, string label)
    {
        var rect = CreateUi("Toggle", parent);
        var box = new GameObject("Box", typeof(RectTransform)).AddComponent<Image>();
        box.rectTransform.SetParent(rect, false);
        box.rectTransform.anchorMin = box.rectTransform.anchorMax = new Vector2(0f, 0.5f);
        box.rectTransform.pivot = new Vector2(0f, 0.5f);
        box.rectTransform.sizeDelta = new Vector2(26f, 26f);
        box.color = new Color(0.15f, 0.12f, 0.25f);
        var check = CreateStretch("Checkmark", box.rectTransform, new Color(0.45f, 0.95f, 0.55f));
        check.offsetMin = new Vector2(5f, 5f);
        check.offsetMax = new Vector2(-5f, -5f);

        var text = new GameObject("Label", typeof(RectTransform)).AddComponent<Text>();
        text.rectTransform.SetParent(rect, false);
        text.rectTransform.anchorMin = Vector2.zero;
        text.rectTransform.anchorMax = Vector2.one;
        text.rectTransform.offsetMin = new Vector2(36f, 0f);
        text.rectTransform.offsetMax = Vector2.zero;
        text.text = label;
        text.fontSize = 16;
        text.color = new Color(0.85f, 0.85f, 0.95f);
        text.alignment = TextAnchor.MiddleLeft;

        var toggle = rect.gameObject.AddComponent<Toggle>();
        toggle.targetGraphic = box;
        toggle.graphic = check.GetComponent<Image>();
        toggle.isOn = true;
        return toggle;
    }

    private static RectTransform CreateStretch(string name, RectTransform parent, Color color)
    {
        var image = new GameObject(name, typeof(RectTransform)).AddComponent<Image>();
        image.rectTransform.SetParent(parent, false);
        image.rectTransform.anchorMin = Vector2.zero;
        image.rectTransform.anchorMax = Vector2.one;
        image.rectTransform.sizeDelta = Vector2.zero;
        image.color = color;
        image.raycastTarget = false;
        return image.rectTransform;
    }

    // ---------- Animator: состояния Idle (пульс) и Spin (оборот), триггер Spin ----------

    private void BuildAnimatedStar(Sprite starSprite)
    {
        var star = new GameObject("Animated Star");
        star.transform.position = new Vector3(0f, -2.6f, 0f);
        var renderer = star.AddComponent<SpriteRenderer>();
        renderer.sprite = starSprite;
        renderer.sortingOrder = 3;
        star.AddComponent<ClickToSpin>();

        var idle = new AnimationClip { name = "Idle", wrapMode = WrapMode.Loop };
        var pulse = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(0.5f, 1.25f), new Keyframe(1f, 1f));
        idle.SetCurve("", typeof(Transform), "localScale.x", pulse);
        idle.SetCurve("", typeof(Transform), "localScale.y", pulse);

        var spin = new AnimationClip { name = "Spin", wrapMode = WrapMode.Once };
        spin.SetCurve("", typeof(Transform), "localEulerAngles.z", AnimationCurve.EaseInOut(0f, 0f, 0.8f, 360f));
        spin.SetCurve("", typeof(SpriteRenderer), "m_Color.g", AnimationCurve.EaseInOut(0f, 0.4f, 0.8f, 1f));
        spin.AddEvent(new AnimationEvent { time = 0.8f, functionName = "OnSpinDone", stringParameter = "оборот завершён" });

        var controller = new AnimatorController();
        controller.AddParameter("Spin", AnimatorControllerParameterType.Trigger);
        var idleState = controller.AddMotion(idle);
        var spinState = controller.AddMotion(spin);
        idleState.AddTransition(spinState).AddCondition(AnimatorConditionMode.If, 0f, "Spin");
        var back = spinState.AddTransition(idleState);
        back.hasExitTime = true;
        back.exitTime = 1f;

        _starAnimator = star.AddComponent<Animator>();
        _starAnimator.runtimeAnimatorController = controller;
    }

    // ---------- Animation (старая система): монетка из кадров, нарисованных в Texture2D ----------

    private static void BuildCoin()
    {
        const int size = 32;
        const int frames = 6;
        var texture = new Texture2D(size * frames, size) { filterMode = FilterMode.Point };
        texture.Fill(new Color(0f, 0f, 0f, 0f));
        var sprites = new Sprite[frames];
        for (int f = 0; f < frames; f++)
        {
            // Ширина монетки меняется — кажется, что она вращается.
            float halfWidth = 13f * Mathf.Abs(Mathf.Cos(f / (float)frames * Mathf.PI)) + 1.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f - size / 2f) / halfWidth;
                    float dy = (y + 0.5f - size / 2f) / 13f;
                    float d = dx * dx + dy * dy;
                    if (d <= 1f)
                        texture.SetPixel(f * size + x, y, d > 0.7f ? new Color32(176, 112, 20, 255) : new Color32(255, 208, 64, 255));
                }
            }
            sprites[f] = Sprite.Create(texture, new Rect(f * size, 0f, size, size), new Vector2(0.5f, 0.5f), 50f);
        }
        texture.Apply();

        var coin = new GameObject("Coin");
        coin.transform.position = new Vector3(3.5f, -2.6f, 0f);
        coin.AddComponent<SpriteRenderer>().sortingOrder = 3;
        var animation = coin.AddComponent<Animation>();
        var clip = AnimationClip.FromSprites("Spin", sprites, 10f);
        clip.legacy = true;
        animation.AddClip(clip, "Spin");
        animation.clip = clip;
        animation.Play("Spin");
    }
}

/// <summary>Клик по звезде (через EventSystems тоже можно, но это спрайт мира — OnMouseDown) и событие анимации.</summary>
public sealed class ClickToSpin : MonoBehaviour
{
    private void OnMouseDown() => GetComponent<Animator>().SetTrigger("Spin");

    // Вызывается событием клипа Spin (AnimationEvent со stringParameter).
    private void OnSpinDone(string message) => Debug.Log("[UnityUiDemo] AnimationEvent: " + message);
}
