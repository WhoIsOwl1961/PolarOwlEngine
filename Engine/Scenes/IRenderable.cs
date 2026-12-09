using Engine.Graphics;

namespace Engine.Scenes;

/// <summary>
/// Компонент, который умеет рисоваться. Сцена сама собирает такие компоненты,
/// сортирует и рисует: сначала мир (через камеру сцены), потом интерфейс (ScreenSpace).
/// </summary>
public interface IRenderable
{
    /// <summary>Слой: меньше — рисуется раньше (ниже). Например фон -10, мир 0, эффекты 10.</summary>
    int Layer { get; }

    /// <summary>Порядок внутри слоя: меньше — раньше. Для вида сверху удобно ставить позицию Y.</summary>
    float SortKey { get; }

    /// <summary>true — рисовать в экранных координатах поверх мира (интерфейс), без камеры.</summary>
    bool ScreenSpace { get; }

    void Render(SpriteBatch sprites);
}
