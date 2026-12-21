
using DiscordRPC;

namespace OwlEditor;

internal static class EditorDiscordPresence
{
    // Открытый идентификатор приложения NightOwl Engine в Discord, не токен.
    internal const string ApplicationId = "1584446389000347822";

    internal static IDisposable? Start()
    {
        if (!OperatingSystem.IsWindows() ||
            Environment.GetEnvironmentVariable("NIGHTOWL_DISCORD_PRESENCE") == "0")
            return null;

        DiscordRpcClient? rpc = null;
        try
        {
            // Соединение с локальным Discord работает в фоне, без входа из редактора.
            rpc = new DiscordRpcClient(ApplicationId);
            if (!rpc.Initialize())
            {
                rpc.Dispose();
                return null;
            }

            // Не передаём имена проектов, сцен, пути или данные аккаунта.
            rpc.SetPresence(new RichPresence
            {
                Details = "В редакторе",
                Assets = new Assets { LargeImageKey = "nightowl", LargeImageText = "Polar Owl Engine" },
                Timestamps = Timestamps.Now
            });
            return new BrowserlessPresence(rpc);
        }
        catch (Exception ex)
        {
            try { rpc?.Dispose(); } catch { }
            EditorLog.Error("Discord Rich Presence недоступен: " + ex.Message);
            return null;
        }
    }

    private sealed class BrowserlessPresence(DiscordRpcClient rpc) : IDisposable
    {
        public void Dispose()
        {
            // При штатном выходе библиотека очищает статус; сбой Discord не задерживает сохранение.
            try { rpc.Dispose(); }
            catch (Exception ex) { EditorLog.Error("Discord Rich Presence: " + ex.Message); }
        }
    }
}