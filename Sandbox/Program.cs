using System.Text;
using Engine;
using Sandbox;

Console.OutputEncoding = Encoding.UTF8;

var config = new GameConfig
{
    Title = "Sandbox - engine on BRUTAL (stage 1)",
    Width = 1280,
    Height = 720,
    VSync = true,
};

new SandboxGame(config).Run();
