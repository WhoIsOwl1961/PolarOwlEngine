# GameEngine: свой 2D-движок на BRUTAL

Движок для ПК (Windows) на C# и фреймворке BRUTAL. Сейчас готовы этапы 1–7.

## Что уже есть

**Этап 1**
- **Окно и графика:** GLFW + OpenGL 4.1 через пакеты BRUTAL.
- **Игровой цикл:** логика с фиксированным шагом 60 Гц (`FixedUpdate`), `Update` и отрисовка раз в кадр.
- **Клавиатура:** `IsDown`, `WasPressed`, `WasReleased`, `Axis`.
- **Текстуры:** загрузка PNG через stb_image, генерация (цвет, круг, шахматка), режим пиксель-арта без размытия.
- **SpriteBatch:** тысячи спрайтов за один вызов отрисовки, поворот, масштаб, отражение, тонировка, прозрачность, кадры из атласа, прямоугольники.
- **Camera2D:** позиция, зум, поворот, перевод координат экран ↔ мир.

**Этап 2**
- **Окно любого размера.** Игра рисуется в виртуальном разрешении (`GameConfig.Width/Height`) и вписывается в окно без искажений, лишнее место закрывается полосами (`LetterboxColor`). `IntegerScaling` — только целый масштаб для пиксель-арта.
- **Полный экран:** `Window.ToggleFullscreen()`, `Window.SetFullscreen(bool)`, `GameConfig.Fullscreen`.
- **Мышь:** `Mouse.Position` (в координатах игры), `Delta`, `ScrollDelta`, `IsDown/WasPressed/WasReleased`, `IsInsideScreen`, `GetWorldPosition(camera)`.
- Все вызовы BRUTAL сверены с самими пакетами (Ahwoo.BRUTAL.Glfw 2026.10.4, Ahwoo.BRUTAL.OpenGl 2026.10.2).

**Этап 3 — сцены и компоненты (как в Unity)**
- **Scene** — уровень или экран игры: объекты, камера, своя логика (`OnLoad`, `OnUpdate`, `OnFixedUpdate`, `OnUnload`). Переключение: `Game.LoadScene(new МояСцена())`.
- **GameObject** — имя, тег, `Transform`, компоненты; `IsActive` (выключает объект вместе с детьми), `Destroy()` (вместе с детьми).
- **Transform** — позиция, поворот, масштаб и иерархия: дети двигаются, вращаются и масштабируются вместе с родителем. `WorldPosition`, `WorldRotation`, `WorldScale`, `SetParent`.
- **Component** — поведение: `Awake`, `Start`, `FixedUpdate`, `Update`, `LateUpdate`, `OnDestroy`. Внутри доступны `Transform`, `GameObject`, `Scene`, `Keyboard`, `Mouse`, `Time`, `GetComponent<T>()`.
- **Поиск:** `Find(имя)`, `FindWithTag`, `FindAllWithTag`, `FindComponent<T>`, `FindComponents<T>`, `GetComponentInChildren<T>`.
- **Отрисовка:** любой компонент с интерфейсом `IRenderable` рисуется сам. Сортировка по слою (`Layer`) и порядку (`SortKey`, для вида сверху — по Y), интерфейс (`ScreenSpace`) — поверх мира.
- **Готовые компоненты:** `SpriteRenderer` (текстура, кадр, цвет, точка привязки, отражение, слой, сортировка по Y), `CameraFollow` (камера плавно следует за целью).
- Создавать и удалять объекты можно прямо во время игры: удаление происходит в конце шага, новые объекты сразу получают `Start`.

**Этап 4 — ресурсы, текст, анимация, тайлмапы**
- **Content** — менеджер ресурсов: `Content.LoadTexture("player.png", pixelArt: true)`, `LoadFont`, `LoadSpriteSheet`, `GetOrCreate`. Файлы берутся из папки `Assets` рядом с .exe, повторная загрузка ничего не стоит, всё освобождается само при закрытии игры.
- **Текст:** `Sprites.DrawString(шрифт, текст, позиция, цвет, масштаб, выравнивание)`, `Font.MeasureString`. Встроенный шрифт с кириллицей (DejaVu Sans): `Content.DefaultFont` (20 px) и `Content.DefaultFontLarge` (40 px). Свой шрифт — запеки скриптом `Tools/bake_font.py`.
- **TextRenderer** — компонент-надпись: подписи над объектами, счёт, подсказки; привязка, выравнивание, тень, размер в пикселях.
- **SpriteSheet** — атлас кадров (`SpriteSheet.FromGrid`), **SpriteAnimator** — анимации из атласа: `Add("walk", [4, 5, 6, 7], fps: 10)`, `Play("walk")`, событие `Finished`.
- **Tilemap** — карта из клеток: загрузка из строк-рисунка, `GetTile/SetTile`, `WorldToCell/CellToWorld`, анимированные тайлы. Рисует только видимую часть, так что карта может быть огромной.
- **CameraFollow.Bounds** — камера не показывает ничего за краем уровня.
- Спрайты за краем экрана не рисуются (`SpriteBatch.ViewBounds`, `IsVisible`) — экономия на больших уровнях.

**Этап 5 — физика (Box2D)**
- **Rigidbody** — тело: `Dynamic` (падает и толкается), `Kinematic` (двигается кодом, везёт других), `Static`. Скорость, `AddForce`, `AddImpulse`, `AddTorque`, `MovePosition` для платформ, `Teleport`, гравитация тела, затухание, `FixedRotation` для персонажей, `IsBullet` для быстрых снарядов.
- **Коллайдеры:** `BoxCollider` (со скруглением углов), `CircleCollider`, `EdgeCollider` (отрезок). Размер по умолчанию — по спрайту, масштаб объекта учитывается. Трение, упругость, плотность, сдвиг. Коллайдер без Rigidbody — неподвижная стена.
- **Триггеры** (`IsTrigger`): ничего не толкают, только сообщают о входе и выходе.
- **События в компонентах:** `OnCollisionEnter/Exit(Collision)` — с нормалью, точкой и силой удара (`ImpactSpeed`); `OnTriggerEnter/Exit(Collider)`.
- **Запросы:** `Physics.Raycast` (луч), `OverlapPoint`, `OverlapCircle`, `OverlapArea`. Слои столкновений 0–63 (`CollisionLayer`, `CollisionMask`).
- **Плавность:** физика считается 60 раз в секунду, а между шагами положение тел сглаживается — при 100+ FPS ничего не дёргается.
- Всё в пикселях (внутри Box2D — метры, 100 px = 1 м). `Physics.DebugDraw` рисует формы коллайдеров.

**Этап 6 — интерфейс (UI)**
- Два слоя: `Game.UI` — поверх всего (меню паузы, настройки), `Scene.UI` — интерфейс сцены. Интерфейс получает мышь раньше игры: клик по кнопке не уходит в мир (`Mouse.IsOverUI`).
- **Элементы:** `Panel`, `StackPanel` (столбик или строка с отступами), `Label`, `Button`, `Toggle`, `Slider`, `TextBox`, `Image`, `ProgressBar`.
- **Раскладка как в Unity:** `Anchor` + `Pivot` + `Position`, `Size` (0 — по содержимому), `Stretch`, `Padding`, `Spacing`. Всё пересчитывается каждый кадр, поэтому интерфейс сам подстраивается под текст.
- **Поле ввода:** русская и английская раскладка, Backspace/Delete с автоповтором, стрелки, Home/End, Ctrl+V/Ctrl+C. Пока поле активно, игра не получает клавиш (`Keyboard.IsCapturedByUI`).
- Курсор «рука» над кнопками и текстовый над полем, скругления, звук нажатия, общая тема (`UITheme`), прозрачность, `Enabled/Visible`.
- `Game.Paused` — сцена замирает, а меню продолжает работать.

**Этап 7 — звук и сохранения**
- **Звук (OpenAL Soft):** `Content.LoadSound("Sounds/hit.wav")`, `Audio.Play(звук, громкость, высота, панорама)` — до 32 звуков одновременно; `Audio.PlayMusic` — музыка по кругу с плавным входом и сменой трека; `SoundInstance` — управляемый звук (мотор, дождь). Громкости `MasterVolume`, `MusicVolume`, `SfxVolume`, `Muted`. WAV 8/16/24/32 бит и float, моно и стерео; `SoundEffect.FromSamples` — звук, сгенерированный кодом. Нет звуковой карты — игра работает без звука.
- **Сохранения:** `Saves.Save("slot1", данные)` / `Saves.TryLoad("slot1", out данные)` / `LoadOrNew` — любой свой класс в JSON. Надёжная запись через временный файл и резервная копия `.bak`.
- **Настройки игрока:** `Prefs.SetFloat("music", 0.7f)`, `Prefs.GetBool("fullscreen")` — сохраняются при выходе сами.
- Папка: `%AppData%\<GameConfig.SaveFolder>` (по умолчанию — заголовок игры).

## Что нужно

- Windows 10/11 x64.
- Visual Studio 2026 с компонентом «Разработка классических приложений .NET» (.NET 10 SDK).
- Видеокарта с OpenGL 4.1.

## Как запустить

Открой `GameEngine.sln` и нажми F5 (стартовый проект — Sandbox).

**Общие клавиши:** Esc — меню паузы, Tab — следующая сцена, F3 — панель статистики, F11 или Alt+Enter — полный экран, V — включить/выключить VSync, M — звук вкл/выкл. Окно можно растягивать мышью.

**Меню паузы (Esc):** продолжить, следующая сцена, полный экран, VSync, статистика, три ползунка громкости, имя игрока (появится над героем на Площадке), выход. Всё запоминается до следующего запуска.

**Сцена Playground:** WASD или стрелки — ходить, Shift — бег, колесо мыши или Q/E — зум, R — сброс зума, ЛКМ — поставить метку, ПКМ — убрать ближайшую, C — убрать все, H — спрятать/показать спутника, F5 — сохранить, F9 — загрузить (или кнопками справа).

**Сцена Balls:** зажать ЛКМ — сыпать мячики, Space — взрыв из 200 штук, C — убрать все. Мячики живут 6–12 секунд.

**Сцена Village:** WASD или стрелки — ходить. Стены, вода и кусты непроходимы, вода анимирована, камера не выходит за край карты.

**Сцена Physics:** ЛКМ — ящик (с Shift — струя), ПКМ — мяч, Space — взрыв у курсора, B — 300 мячей сверху, C — убрать всё, G — формы коллайдеров, L — лазер к курсору, R — заново. Панель слева: гравитация (можно сделать отрицательной), переключатели, взрыв. Оранжевая платформа везёт ящики, розовая зона считает тела внутри.

## Как сделать свою игру

```csharp
using System.Numerics;
using Engine;
using Engine.Components;
using Engine.Graphics;
using Engine.Input;
using Engine.Scenes;

// Компонент — поведение объекта.
public sealed class Mover : Component
{
    public float Speed { get; set; } = 300f;

    protected override void Update(float dt)
    {
        var direction = new Vector2(Keyboard.Axis(Key.A, Key.D), Keyboard.Axis(Key.W, Key.S));
        Transform.Position += direction * Speed * dt;
    }
}

// Сцена — уровень: создаёт объекты.
public sealed class LevelScene : Scene
{
    protected override void OnLoad()
    {
        // Ресурсы из папки Assets: грузятся один раз и освобождаются движком сами.
        var sheet = Content.LoadSpriteSheet("hero.png", 16, 16);

        var hero = CreateGameObject("Hero");
        hero.Transform.Scale = new Vector2(4f);
        hero.AddComponent(new SpriteRenderer());
        hero.AddComponent(new SpriteAnimator { Sheet = sheet })
            .Add("walk", [0, 1, 2, 3], fps: 10)
            .Play("walk");
        hero.AddComponent<Mover>();

        // Надпись над героем (дочерний объект) и заголовок на экране.
        var label = CreateGameObject("Label", hero);
        label.Transform.Position = new Vector2(0f, -10f);
        label.AddComponent(new TextRenderer { Text = "Герой", Pivot = new Vector2(0.5f, 1f), Shadow = true });

        var title = CreateGameObject("Title");
        title.Transform.Position = new Vector2(20f, 20f);
        title.AddComponent(new TextRenderer { Text = "Уровень 1", Font = Content.DefaultFontLarge, ScreenSpace = true });

        CreateGameObject("Camera").AddComponent(new CameraFollow { Target = hero.Transform });
    }
}

// Игра — запускает первую сцену.
public sealed class MyGame : Game
{
    public MyGame() : base(new GameConfig { Title = "My Game" }) { }

    protected override void Load() => LoadScene(new LevelScene());

    protected override void Update(float dt)
    {
        if (Keyboard.WasPressed(Key.Escape)) Quit();
    }
}

// Program.cs: new MyGame().Run();
```

Координаты в игре всегда в виртуальных пикселях: экран 1280×720 остаётся 1280×720 и в маленьком окне, и на 4K-мониторе.

### Физика, интерфейс, звук, сохранения

```csharp
using Engine.Physics;
using Engine.UI;

// Ящик, который падает и звенит при ударе.
var box = CreateGameObject("Box");
box.Transform.Position = new Vector2(400f, 100f);
box.AddComponent(new SpriteRenderer { Texture = crate });
box.AddComponent(new Rigidbody());
box.AddComponent(new BoxCollider { Bounciness = 0.2f }); // размер — по спрайту

// Пол: коллайдер без Rigidbody не двигается.
var floor = CreateGameObject("Floor");
floor.Transform.Position = new Vector2(640f, 700f);
floor.AddComponent(new BoxCollider { Size = new Vector2(1280f, 40f) });

// Реакция на удар — в любом компоненте объекта.
public sealed class Crate : Component
{
    protected override void OnCollisionEnter(Collision collision)
    {
        if (collision.ImpactSpeed > 200f)
            Game.Audio.Play(Content.LoadSound("Sounds/hit.wav"), volume: 0.5f);
    }
}

// Луч: что под прицелом?
if (Physics.Raycast(gun, direction, 1000f, out RaycastHit hit))
    hit.GameObject.Destroy();

// Меню.
var menu = UI.Add(new StackPanel { Anchor = new(0.5f, 0.5f), Pivot = new(0.5f, 0.5f), ShowBackground = true, Padding = 20f });
menu.Add(new Label("Главное меню") { Font = Content.DefaultFontLarge });
menu.Add(new Button("Играть", () => Game.LoadScene(new LevelScene())));
menu.Add(new Slider { Max = 100f, Value = 70f }).ValueChanged += v => Game.Audio.MusicVolume = v / 100f;
menu.Add(new Button("Выход", Game.Quit));

// Сохранение прогресса.
Game.Saves.Save("slot1", new Progress { Level = 3, Coins = 120 });
var progress = Game.Saves.LoadOrNew<Progress>("slot1");
```

## Как честно мерить скорость

- **Release + Ctrl+F5.** В сборке Debug код не оптимизирован, а под отладчиком (F5) он ещё медленнее — в разы. Переключи конфигурацию на панели Visual Studio с Debug на Release и запускай через «Отладка → Запуск без отладки» (Ctrl+F5).
- **Смотри миллисекунды, а не только FPS.** С VSync FPS упирается в частоту монитора, а если кадр не успевает за 16,7 мс, FPS сразу проседает до 30–45. `Time.UpdateMs` и `Time.RenderMs` показывают, сколько процессор на самом деле тратит на логику и отрисовку кадра. Бюджет при 60 FPS — 16,7 мс на всё.
- **Клавиша V** включает и выключает VSync.
- **Ограничение FPS:** `GameConfig.MaxFps` при запуске или `Game.MaxFps` прямо во время игры (0 — без ограничения). В Sandbox стоит 100 и VSync выключен. Если включить VSync, FPS будет меньшим из двух: лимита и частоты монитора.
- **Компоненты стоят только то, что делают.** Движок вызывает у компонента лишь те методы, которые он переопределил (`Update`, `FixedUpdate`, `LateUpdate`), как Unity. Поэтому не оставляй пустые `override`: движок увидит переопределение и будет вызывать такой метод каждый кадр.

## Структура

```
Engine/                 библиотека движка
  Core/                 Game, GameHost (цикл и ввод), GameWindow, GameConfig, GameTime, ContentManager, FrameLimiter, RectInt, RectF
  Core/                 + SaveSystem, Preferences
  Scenes/               Scene, GameObject, Transform, Component, IRenderable
  Components/           SpriteRenderer, SpriteAnimator, TextRenderer, Tilemap, CameraFollow
  Physics/              PhysicsWorld, Rigidbody, Collider (Box, Circle, Edge), Collision, RaycastHit
  UI/                   UICanvas, UIElement, UITheme, Panel, StackPanel, Label, Button, Toggle, Slider, TextBox, Image, ProgressBar
  Audio/                AudioSystem, SoundEffect, SoundInstance
  Resources/            встроенный шрифт (зашит в Engine.dll)
  Input/                Key, Keyboard, Mouse, MouseButton
  Graphics/             SpriteBatch, Texture, Font, SpriteSheet, SpriteAnimation, Camera2D, ScreenScaler, Color, Shaders
Sandbox/                тестовая игра
  Scenes/               PlaygroundScene, BallsScene, VillageScene, PhysicsScene
  Components/           PlayerController, TileWalker, Rotator, Pulse, ColorCycle, TileField, StaminaBar, Crosshair, Bouncer, Lifetime, HudText,
                        ImpactSound, TriggerZone, MovingPlatform, Laser
  PauseMenu.cs          меню паузы на Game.UI
  Assets/               player.png, tile.png, hero_sheet.png, tileset.png, Sounds/*.wav (синтезированы для песочницы)
Tools/
  bake_font.py          запекает любой TTF-шрифт в атлас для движка
```

BRUTAL используется только в `Core/GameHost.cs`, `Core/GameWindow.cs` и в папках `Graphics`, `Physics`, `Audio`. Игры от него не зависят.

## Лицензия BRUTAL: что нужно при выпуске игры

BRUTAL бесплатен и без роялти, но лицензия требует от готовой игры:

1. копирайт BRUTAL в титрах;
2. логотип BRUTAL перед началом игры (логотип лежит в репозитории BRUTAL, папка `docs/branding`);
3. файл `NOTICE.txt` рядом с игрой.

Систему заставок (логотип BRUTAL и заставку студии) сделаем на этапе 10.

Box2D (MIT) и OpenAL Soft (LGPL, подключается как отдельная библиотека openal) входят в пакеты BRUTAL; их тексты лицензий лежат в пакетах (папка `LICENSES`) — их тоже нужно положить рядом с игрой. Это сделаем автоматически на этапе 10.

Встроенный шрифт — DejaVu Sans: свободная лицензия, его можно распространять с игрой. Текст лицензии — в `Engine/Resources/DejaVu-LICENSE.txt`, положи его рядом с игрой вместе с NOTICE.txt.

## План дальше

8. Сцены в JSON.
9. Редактор на Dear ImGui (тоже есть в BRUTAL).
10. Сборка игры, заставки, NOTICE.txt.
