using System.Text;
using Engine;
using Sandbox;

Console.OutputEncoding = Encoding.UTF8;

var config = new GameConfig
{
    Title = "Sandbox - engine on BRUTAL",
    Width = 1280,           // виртуальное разрешение игры (и стартовый размер окна)
    Height = 720,
    Resizable = true,       // окно можно тянуть мышью, игра впишется с полосами
    IntegerScaling = false, // true — только целый масштаб, для чёткого пиксель-арта
    VSync = false,          // без привязки к частоте монитора (V в игре — включить)
    MaxFps = 100,           // не больше 100 кадров в секунду
    SaveFolder = "OneOwlStep/Sandbox", // сохранения: %AppData%\OneOwlStep\Sandbox
    StudioName = "One Owl Step",       // заставка студии после логотипа BRUTAL
    Icon = "icon.png",                 // значок окна (Assets/icon.png); значок .exe — в Sandbox.csproj
#if DEBUG
    EnableEditor = true,               // F1 — редактор сцен (только в Debug, в выпуск не попадает)
#endif
};

new SandboxGame(config).Run();
