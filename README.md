# Polar Owl Engine

**Движок на C# для 2D-игр и пиксель-арта.** Проект One Owl Step на базе BRUTAL. Раньше он назывался NightOwl Engine; новое название не меняет формат существующих проектов.

## Что можно сделать

Собрать сцену из объектов и компонентов, поставить камеру, оживить спрайты и добавить столкновения. Игровая логика пишется на обычном C#: движение, интерфейс, звук и сохранения не требуют отдельного языка сценариев. Для пиксельной графики можно задать внутреннее разрешение и целочисленный масштаб.

Polar Owl Engine разрабатывается для Windows. В основе окна и рендера — GLFW и OpenGL, физика использует Box2D, звук — OpenAL. Это развивающийся движок: состав инструментов зависит от версии исходников.

## Быстрый старт

Нужны Windows x64, .NET SDK 10 или новее с поддержкой `net10.0` и видеокарта с OpenGL 4.1. Выполни из корня репозитория:

```powershell
dotnet run --project Sandbox/Sandbox.csproj
```

**Sandbox** — игровые сцены для проверки движка. Открой `GameEngine.sln` в Visual Studio, если хочешь запускать их под отладчиком.

### Работа с редактором

Отдельное приложение **OwlEditor** открывает проекты с файлом `project.owl`. В нём можно собирать сцены, настраивать компоненты в инспекторе и запускать игру кнопкой Play. Пауза и пошаговый запуск помогают разобрать поведение кадр за кадром.

Если в твоей версии исходников есть папка `OwlEditor`, запусти редактор командой:

```powershell
dotnet run --project OwlEditor/OwlEditor.csproj
```

Готовые проекты не нужно переносить или переименовывать из-за смены бренда. Знакомые имена `project.owl`, `OwlEditor` и `OwlEngine.props` сохраняются.

## Перенос игр и приложений из Unity

Polar Owl Engine – самостоятельный движок. Модуль `Engine.UnityCompat` предоставляет **частичную совместимость исходного C#-кода с Unity API**, но не является Unity Runtime или автоматическим конвертером проектов. Для запуска перенесённого проекта Unity и её DLL не нужны. Начинать проще с 2D-игр и приложений с отдельной C#-логикой.

### Пошаговая инструкция

1. Сохрани резервную копию проекта Unity. Запусти OwlEditor командой `dotnet run --project OwlEditor/OwlEditor.csproj` из корня репозитория и создай новый проект **2D, C#** в отдельной папке. Проверь запуск пустого проекта.
2. В созданном `.csproj` установи `<OwlUnityCompat>true</OwlUnityCompat>` до импорта `OwlEngine.props`. Импорт уже подключает `Engine.dll` и `Engine.UnityCompat.dll`; режим совместимости добавляет псевдонимы `Object` и `Random`, настройки компиляции для кода Unity. Не подключай оригинальные Unity DLL.
3. Перенеси собственные C#-файлы в `Scripts/`. Сначала независимую логику (правила, расчёты, состояние, модели данных), затем компоненты `MonoBehaviour` с `using UnityEngine;`. Исправляй неподдерживаемые вызовы по ошибкам компиляции. Сохрани сгенерированный `Program.cs` с `ProjectGame.Launch()` – он автоматически подключает слой совместимости, когда сборка игры его использует.
4. Перенеси исходные ресурсы в `Assets/`. Например, для `Resources.Load<Sprite>("UI/icon")` положи `icon.png` в `Assets/Resources/UI/`. Используй PNG/JPG/BMP/TGA для изображений, WAV для звука, текстовые данные (JSON, TXT, CSV); шрифты загружаются из атласа с JSON. Воссоздай нарезку атласов, точки привязки и `pixelsPerUnit`; для пиксель-арта используй `FilterMode.Point`.
5. В OwlEditor воссоздай сцены `.scene`, прикрепи собственные скрипты к объектам, восстанови параметры и связи. Встроенные компоненты слоя совместимости (`UnityEngine.SpriteRenderer`, `Camera` и др.) создавай кодом; в меню компонентов редактора представлены нативные аналоги. Старые `.unity`, `.prefab`, `.meta` и `.controller` не импортируются как готовые сцены, префабы или контроллеры. Для приложений перенеси экраны, кнопки, обработчики и компоновку интерфейса по одному. Проверь стартовую сцену, виртуальное разрешение, камеру, ввод и сортировку.
6. Запусти «Играть» или `dotnet run --project <имя проекта>.csproj`. Проверяй по одной механике или экрану, сравнивая поведение с исходной версией. Сохранения и настройки требуют отдельной миграции: `PlayerPrefs` здесь хранится в `preferences.cfg`; данные Unity автоматически не копируются. Проверь выпуск отдельно, включая лицензии ресурсов.

### Что можно сохранить, а что адаптировать

| Система Unity | Как переносить |
| --- | --- |
| `GameObject`, `MonoBehaviour`, `Transform`, `Awake`, `Start`, `Update`, `FixedUpdate`, `LateUpdate`, корутины | Частично совместимые реализации в `Engine.UnityCompat`. Объекты и компоненты можно создавать кодом. |
| `Vector2`, `Vector3`, `Mathf`, `Color`, `Time`, `Random`, `Debug`, старый `Input` | Доступны аналоги. `Horizontal`/`Vertical` работают с A/D/W/S и стрелками без сглаживания. Координаты слоя 2D: Y вверх, 100 пикселей на единицу по умолчанию. |
| `SpriteRenderer`, `Sprite.Create`, `Texture2D`, `Camera`, `AudioSource`, `AudioClip`, `PlayerPrefs`, `Resources` | Поддерживаемые части API; проверь конкретные методы и форматы ресурсов. |
| Canvas, `UnityEngine.UI`, TextMeshPro, `Animator`, `Animation` | Реализован поднабор UI и анимаций. Контроллеры Animator собираются кодом; Unity-файлы контроллеров не читаются. |
| Unity Physics, Rigidbody/Collider, 3D, шейдеры URP/HDRP, UnityEditor, новый Input System, сторонние Unity-пакеты | Нужна адаптация под API Polar Owl Engine или замена. Нативная физика 2D – `Engine.Physics` (Box2D). 3D использует нативные `Model3D` и `SceneCamera3D`; UnityCompat Transform работает прежде всего в 2D. |

### Пример: перенос движения персонажа

Создай `Scripts/MigratedPlayer.cs`, прикрепи компонент к объекту в 2D-сцене, положи изображение в `Assets/Resources/player.png` и запусти игру. Этот код в стиле Unity использует существующие методы слоя совместимости:

```csharp
using UnityEngine;

public sealed class MigratedPlayer : MonoBehaviour
{
    public float speed = 3f;

    private void Start()
    {
        var renderer = gameObject.AddComponent<SpriteRenderer>();
        var texture = Resources.Load<Texture2D>("player");
        if (texture == null) return;
        texture.filterMode = FilterMode.Point;
        renderer.sprite = Sprite.Create(texture,
            new Rect(0, 0, texture.width, texture.height),
            new Vector2(0.5f, 0.5f), 100f);
    }

    private void Update()
    {
        transform.position += new Vector3(Input.GetAxisRaw("Horizontal"), 0f, 0f)
                              * speed * Time.deltaTime;
    }
}
```

Более полный пример – [Sandbox/UnityPort/UnityDemo.cs](Sandbox/UnityPort/UnityDemo.cs) и [Sandbox/Scenes/UnityDemoScene.cs](Sandbox/Scenes/UnityDemoScene.cs). Исходники адаптеров находятся в [Engine.UnityCompat/](Engine.UnityCompat/), настройки переноса – в [Engine/Build/OwlEngine.props](Engine/Build/OwlEngine.props).

### Языки скриптов

При создании проекта можно выбрать C#, Python, C++, C, Rust, JavaScript, TypeScript, Java, Go или Lua. Для переноса Unity-скриптов выбирай C#: он предоставляет полный API движка. Остальные языки используют общий API игровых скриптов и требуют соответствующих инструментов сборки или сред выполнения. Для Android пока используется C#. Подробности и примеры – в [Scripting.md](Scripting.md).

## Где что лежит

| Папка | Для чего нужна |
| --- | --- |
| `Engine/` | Игровой цикл, сцены, рендер, ввод, физика, интерфейс и звук |
| `Sandbox/` | Примеры и площадка для экспериментов |
| `Tools/` | Вспомогательные инструменты для разработки |

## Перед выпуском игры

- **Заставка BRUTAL.** До начала игры покажи официальный логотип BRUTAL без перекраски и обрезки. Масштабировать можно, но он должен оставаться читаемым и не уступать по заметности другим логотипам.
- **Титры.** Укажи BRUTAL и копирайт Ahwoo Limited. В сборках с `EngineCredits.Lines` можно взять готовые строки оттуда.
- **Файлы рядом с игрой.** Включи `NOTICE.txt`, тексты применимых лицензий и уведомления о сторонних компонентах. После экспорта проверь, что они попали в архив.
- **Знак движка.** По требованиям проекта используй значок Polar Owl Engine там, где отмечаешь, на каком движке сделана игра. Это отдельный знак: он не заменяет обязательный логотип BRUTAL на заставке.

Полные условия BRUTAL и сторонних библиотек смотри в текстах лицензий, приложенных к используемой версии.

## Авторы и технологии

Разработка: **One Owl Step** · [YouTube](https://www.youtube.com/@OneOwlStepstudio).

Движок работает на **BRUTAL**.
