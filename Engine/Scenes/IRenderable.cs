using Engine.Graphics;

namespace Engine.Scenes;

/*
 * Компонент, который умеет рисоваться. Сцена сама собирает такие компоненты,
 * сортирует и рисует: сначала мир (через камеру сцены), потом интерфейс (ScreenSpace).
 */
public interface IRenderable
{
    /* Слой: меньше — рисуется раньше (ниже). Например фон -10, мир 0, эффекты 10. */
    int Layer { get; }

    /* Порядок внутри слоя: меньше — раньше. Для вида сверху удобно ставить позицию Y. */
    float SortKey { get; }

    /* true — рисовать в экранных координатах поверх мира (интерфейс), без камеры. */
    bool ScreenSpace { get; }

    void Render(SpriteBatch sprites);
}
