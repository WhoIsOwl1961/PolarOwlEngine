using System.Numerics;
using Engine.Scenes;

namespace Sandbox;

/// <summary>
/// Сцена «Unity»: проверка слоя Engine.UnityCompat. Сцена движка только подключает слой
/// и создаёт один объект со скриптом UnityPort.UnityDemo — всё остальное написано на API Unity.
/// </summary>
public sealed class UnityDemoScene : Scene
{
    protected override void OnLoad()
    {
        // Слой Unity для этой сцены: Y вверх, (0,0) в центре, [RuntimeInitializeOnLoadMethod] из этой сборки.
        UnityEngine.UnityRuntime.Attach(Game, typeof(UnityDemoScene).Assembly);
        new UnityEngine.GameObject("Unity Demo").AddComponent<UnityPort.UnityDemo>();

        HudText.Title(this, "Unity", new Vector2(20f, 16f));
        HudText.Hint(this,
            "Слой Engine.UnityCompat: код сцены — MonoBehaviour на API Unity (папка UnityPort)\n" +
            "Карточка (9-slice) ездит корутиной, клик — звук, цвет, PlayerPrefs · справа — Canvas: кнопка, ползунок, переключатель\n" +
            "Звезда внизу — Animator (клик или кнопка — оборот), монетка — Animation из кадров Texture2D · Esc — меню · Tab — дальше");
    }

    // Остальные сцены Sandbox — на API движка: отключаем слой, чтобы их камера осталась обычной.
    protected override void OnUnload() => UnityEngine.UnityRuntime.Detach(Game);
}
