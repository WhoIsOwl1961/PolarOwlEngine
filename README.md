# GameEngine: свой 2D-движок на BRUTAL (этап 1)

Основа движка для ПК (Windows) на C# и фреймворке BRUTAL: окно, игровой цикл, ввод, текстуры, пакетный рендер спрайтов, камера и тестовая сцена.

## Что уже есть

- **Окно и графика:** GLFW + OpenGL 4.1 через пакеты BRUTAL.
- **Игровой цикл:** логика с фиксированным шагом 60 Гц (`FixedUpdate`), `Update` и `Draw` раз в кадр, плавная отрисовка между шагами (`Time.Alpha`).
- **Клавиатура:** `IsDown`, `WasPressed`, `WasReleased`, `Axis`.
- **Текстуры:** загрузка PNG через stb_image, генерация (цвет, круг, шахматка), режим пиксель-арта без размытия.
- **SpriteBatch:** тысячи спрайтов за один вызов отрисовки, поворот, масштаб, отражение, тонировка, прозрачность, кадры из атласа, прямоугольники.
- **Camera2D:** позиция, зум, поворот, перевод координат экран ↔ мир.
- **Sandbox:** тестовая сцена, которая всё это проверяет.

## Что нужно

- Windows 10/11 x64.
- Visual Studio 2026 с компонентом «Разработка классических приложений .NET» (нужен .NET 10 SDK: BRUTAL требует .NET 10).
- Видеокарта с OpenGL 4.1. Vulkan на этом этапе не нужен.
- Интернет при первой сборке: NuGet сам скачает пакеты BRUTAL.

## Как запустить

1. Распакуй архив и открой `GameEngine.sln`.
2. Sandbox уже назначен запускаемым проектом. Если нет: правый клик по Sandbox → «Назначить автозагружаемым проектом».
3. Нажми F5.

Откроется окно с полем и персонажем, рядом консоль с FPS и отладкой ввода.

**Управление:** WASD или стрелки — ходить, Shift — бег (тратит выносливость, полоска слева вверху), Q/E — зум, R — сбросить зум, Esc — выход.

## Как сделать свою игру

```csharp
using System.Numerics;
using Engine;
using Engine.Graphics;
using Engine.Input;

public sealed class MyGame : Game
{
    private Texture _hero = null!;
    private Vector2 _position = new(640, 360);

    public MyGame() : base(new GameConfig { Title = "My Game" }) { }

    protected override void Load() =>
        _hero = Texture.Load(ContentPath.Get("Assets/hero.png"), pixelArt: true);

    protected override void Update(float dt)
    {
        _position.X += Keyboard.Axis(Key.A, Key.D) * 300 * dt;
        if (Keyboard.WasPressed(Key.Escape)) Quit();
    }

    protected override void Draw()
    {
        Sprites.Begin();
        Sprites.Draw(_hero, _position, Color.White);
        Sprites.End();
    }

    protected override void Unload() => _hero.Dispose();
}

// Program.cs: new MyGame().Run();
```

## Структура

```
Engine/                 библиотека движка
  Core/                 Game, GameHost (окно и цикл), GameConfig, GameTime, ContentPath, RectInt
  Input/                Key, Keyboard
  Graphics/             SpriteBatch, Texture, Camera2D, Color, Shaders, GlNative
Sandbox/                тестовая игра
  Assets/               player.png, tile.png
```

BRUTAL используется только в `Core/GameHost.cs` и в папке `Graphics`. Остальной код и игры от него не зависят, поэтому основу можно менять, не переписывая игры.

## Важно про этот этап

- **Проект не собирался до отправки.** Все вызовы BRUTAL взяты из официальных примеров (`samples/Demo/DemoBox2D.cs`, `DemoTexturedQuad.cs`, `DemoGltfViewer.cs`, `samples/Hello/HelloStb.cs`). Если сборка упадёт, скопируй «Список ошибок» из Visual Studio и пришли: поправим.
- **Обходное решение 1. Прозрачность** включается через `opengl32.dll` (`Graphics/GlNative.cs`): в примерах BRUTAL нет вызова BlendFunc, и его точное имя не подтверждено. Работает только на Windows. Потом заменим на вызовы BRUTAL.
- **Обходное решение 2. Клавиши** переводятся в числовые коды GLFW (`Keyboard.OnRawKeyEvent`). При первом запуске в консоли должно появиться, например, `[Input] Escape -> код 256`. Если коды другие или клавиши не реагируют, пришли вывод консоли.
- **Окно пока фиксированного размера, мыши пока нет.** Это этап 2.

## Лицензия BRUTAL: что нужно при выпуске игры

BRUTAL бесплатен и без роялти, но лицензия требует от готовой игры:

1. копирайт BRUTAL в титрах;
2. логотип BRUTAL перед началом игры (логотип лежит в репозитории BRUTAL, папка `docs/branding`);
3. файл `NOTICE.txt` рядом с игрой.

Систему заставок (логотип BRUTAL и заставку студии) сделаем на этапе 10.

## План дальше

2. Изменяемый размер окна, виртуальное разрешение, мышь, замена обходных решений.
3. Сцены, GameObject и компоненты.
4. Текст (FreeType из BRUTAL), анимация спрайтов, атласы, тайлмапы.
5. 2D-физика (Box2D из BRUTAL).
6. UI: кнопки, панели, раскладки.
7. Звук (OpenAL из BRUTAL), сохранения.
8. Сцены в JSON.
9. Редактор на Dear ImGui (тоже есть в BRUTAL).
10. Сборка игры, заставки, NOTICE.txt.
