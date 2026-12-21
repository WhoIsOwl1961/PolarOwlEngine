#nullable disable
using System.Collections;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Sandbox.UnityPort;

// Проверка слоя Engine.UnityCompat: этот файл написан так, как пишут в Unity
// (MonoBehaviour, Sprite.Create, SpriteRenderer, корутины, OnMouseDown, AudioClip.Create, PlayerPrefs).
// Мир в единицах Unity: Y вверх, (0,0) — центр экрана, 100 пикселей на единицу.

/// <summary>Собирает сцену: камера, рамка 9-slice, карточка, звёзды-метки по углам.</summary>
public sealed class UnityDemo : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void BeforeSceneLoad() => Debug.Log("[UnityDemo] RuntimeInitializeOnLoadMethod: BeforeSceneLoad");

    [RuntimeInitializeOnLoadMethod]
    private static void AfterSceneLoad()
    {
        Debug.Log("[UnityDemo] RuntimeInitializeOnLoadMethod: AfterSceneLoad");
        Application.quitting += () => Debug.Log("[UnityDemo] Application.quitting — игра закрывается");
    }

    private void Awake() => Debug.Log($"[UnityDemo] Awake. Сохранения и player.log: {Application.persistentDataPath}");

    private void Start()
    {
        Camera.main.backgroundColor = new Color32(22, 24, 36, 255);

        // Атлас 128×64: слева панель 48×48 с рамкой 12 px (9-slice), справа звезда 32×32.
        var atlas = Resources.Load<Texture2D>("unity_atlas");
        if (atlas == null)
        {
            Debug.LogError("[UnityDemo] Нет Assets/Resources/unity_atlas.png");
            return;
        }
        atlas.filterMode = FilterMode.Point;
        var panel = Sprite.Create(atlas, new Rect(0f, 16f, 48f, 48f), new Vector2(0.5f, 0.5f), 100f, 0,
            SpriteMeshType.FullRect, new Vector4(12f, 12f, 12f, 12f));
        var star = Sprite.Create(atlas, new Rect(64f, 32f, 32f, 32f), new Vector2(0.5f, 0.5f), 100f);

        // Большая рамка во весь экран — тот же спрайт 48×48, растянутый 9-slice: углы не искажаются.
        var frame = new GameObject("Frame");
        var frameRenderer = frame.AddComponent<SpriteRenderer>();
        frameRenderer.sprite = panel;
        frameRenderer.drawMode = SpriteDrawMode.Sliced;
        frameRenderer.size = new Vector2(11.6f, 6.2f);
        frameRenderer.color = new Color(1f, 1f, 1f, 0.35f);
        frameRenderer.sortingOrder = -10;

        // Метки осей: звезда в (0,0), «вверху слева» (-5, 2.5) и «внизу справа» (5, -2.5) — проверка Y вверх.
        var origin = CreateStar("Star (0, 0)", star, Vector3.zero, 0.6f);
        Instantiate(origin, new Vector3(-5f, 2.5f, 0f), Quaternion.identity).name = "Star (-5, 2.5)";
        var bottomRight = Instantiate(origin.gameObject);
        bottomRight.name = "Star (5, -2.5)";
        bottomRight.transform.position = new Vector3(5f, -2.5f, 0f);

        // Карточка: 9-slice 2.4×1.4 единицы, ездит корутиной, кликается, пищит.
        var card = new GameObject("Card");
        card.transform.position = new Vector3(-4.5f, 1.5f, 0f);
        var cardRenderer = card.AddComponent<SpriteRenderer>();
        cardRenderer.sprite = panel;
        cardRenderer.drawMode = SpriteDrawMode.Sliced;
        cardRenderer.size = new Vector2(2.4f, 1.4f);
        cardRenderer.sortingOrder = 5;
        card.AddComponent<ClickableCard>();

        // На карточке — звезда-ребёнок, крутится против часовой стрелки (положительный угол, как в Unity).
        var icon = CreateStar("Icon", star, Vector3.zero, 1f);
        icon.transform.SetParent(card.transform, false);
        icon.transform.localPosition = new Vector3(-0.7f, 0f, -0.1f);
        icon.sortingOrder = 6;
        icon.gameObject.AddComponent<Spinner>();

        // Интерфейс (Canvas, кнопки, ползунок) и анимации (Animator, Animation).
        gameObject.AddComponent<UnityUiDemo>();

        Debug.Log($"[UnityDemo] Готово: экран {Screen.width}×{Screen.height}, orthographicSize = {Camera.main.orthographicSize}");
    }

    private static SpriteRenderer CreateStar(string name, Sprite sprite, Vector3 position, float alpha)
    {
        var go = new GameObject(name);
        go.transform.position = position;
        var renderer = go.AddComponent<SpriteRenderer>();
        renderer.sprite = sprite;
        renderer.color = new Color(1f, 1f, 1f, alpha);
        return renderer;
    }
}

/// <summary>Карточка: корутина водит её по прямоугольнику, клик — звук, цвет, «пульс».</summary>
public sealed class ClickableCard : MonoBehaviour
{
    private const string ClicksKey = "unity_demo_clicks";

    public Vector3[] waypoints =
    {
        // Справа — панель интерфейса, поэтому маршрут сдвинут влево.
        new(-4.5f, 1.5f, 0f), new(1.5f, 1.5f, 0f), new(1.5f, -1.5f, 0f), new(-4.5f, -1.5f, 0f),
    };

    public float moveTime = 1.4f;

    private SpriteRenderer _renderer;
    private AudioSource _audio;
    private AudioClip _blip;
    private Coroutine _pulse;
    private int _clicks;

    private void Awake()
    {
        _renderer = GetComponent<SpriteRenderer>();
        _audio = gameObject.AddComponent<AudioSource>();
        _audio.playOnAwake = false;
        _blip = CreateBlip();
        _clicks = PlayerPrefs.GetInt(ClicksKey, 0);
    }

    // Start-корутина, как в Unity: бесконечный обход точек.
    private IEnumerator Start()
    {
        int index = 1;
        while (true)
        {
            yield return MoveTo(waypoints[index]); // вложенный IEnumerator
            yield return new WaitForSeconds(0.3f);
            index = (index + 1) % waypoints.Length;
        }
    }

    private IEnumerator MoveTo(Vector3 target)
    {
        Vector3 from = transform.position;
        for (float t = 0f; t < 1f; t += Time.deltaTime / moveTime)
        {
            transform.position = Vector3.Lerp(from, target, Mathf.SmoothStep(0f, 1f, t));
            yield return null;
        }
        transform.position = target;
    }

    private void OnMouseEnter() => _renderer.color = new Color(_renderer.color.r, _renderer.color.g, _renderer.color.b, 0.8f);

    private void OnMouseExit() => _renderer.color = new Color(_renderer.color.r, _renderer.color.g, _renderer.color.b, 1f);

    private void OnMouseDown()
    {
        _clicks++;
        PlayerPrefs.SetInt(ClicksKey, _clicks);
        PlayerPrefs.Save();

        _audio.pitch = Random.Range(0.9f, 1.15f);
        _audio.PlayOneShot(_blip, 0.8f);
        _renderer.color = Color.HSVToRGB(Random.value, 0.45f, 1f);

        if (_pulse != null)
            StopCoroutine(_pulse);
        _pulse = StartCoroutine(PulseRoutine());

        Vector3 mouse = Camera.main.ScreenToWorldPoint(Input.mousePosition);
        Debug.Log($"[UnityDemo] Клик №{_clicks} (всего, PlayerPrefs). Карточка в {transform.position}, мышь в мире {(Vector2)mouse}, на экране {Input.mousePosition}");
    }

    private IEnumerator PulseRoutine()
    {
        const float duration = 0.25f;
        for (float t = 0f; t < duration; t += Time.deltaTime)
        {
            float scale = 1f + 0.15f * Mathf.Sin(t / duration * Mathf.PI);
            transform.localScale = new Vector3(scale, scale, 1f);
            yield return null;
        }
        transform.localScale = Vector3.one;
        _pulse = null;
    }

    private void OnDisable() => Debug.Log("[UnityDemo] Карточка: OnDisable (корутины остановлены)");

    private void OnApplicationQuit() => Debug.Log("[UnityDemo] OnApplicationQuit");

    /// <summary>Короткий «блип»: синус с повышением тона и затуханием, сгенерирован кодом.</summary>
    private static AudioClip CreateBlip()
    {
        const int frequency = 44100;
        const float length = 0.18f;
        int samples = (int)(frequency * length);
        var clip = AudioClip.Create("blip", samples, 1, frequency, false);
        var data = new float[samples];
        float phase = 0f;
        for (int i = 0; i < samples; i++)
        {
            float t = i / (float)frequency;
            float tone = Mathf.Lerp(880f, 1320f, t / length);
            phase += 2f * Mathf.PI * tone / frequency;
            float fade = 1f - t / length;
            data[i] = Mathf.Sin(phase) * fade * fade * 0.6f;
        }
        clip.SetData(data, 0);
        return clip;
    }
}

/// <summary>Крутит объект: положительная скорость — против часовой стрелки.</summary>
public sealed class Spinner : MonoBehaviour
{
    public float degreesPerSecond = 90f;

    private void Update() => transform.Rotate(0f, 0f, degreesPerSecond * Time.deltaTime);
}
