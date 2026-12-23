namespace Engine;

/*
 * Пути к файлам игры относительно папки, где лежит .exe.
 * Так ресурсы находятся и при запуске из Visual Studio, и из готовой сборки.
 */
public static class ContentPath
{
    public static string Get(string relativePath) =>
        Path.Combine(AppContext.BaseDirectory, relativePath);
}
