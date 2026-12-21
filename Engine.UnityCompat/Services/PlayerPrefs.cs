using System;
using Engine;

namespace UnityEngine;

/// <summary>
/// Настройки игрока «ключ → значение» как в Unity, поверх Game.Prefs движка
/// (файл preferences.cfg в папке сохранений игры). Записываются при выходе или по Save().
/// </summary>
public static class PlayerPrefs
{
    private static Preferences s_fallback;

    private static Preferences Prefs
    {
        get
        {
            var game = UnityRuntime.Game;
            if (game is not null)
                return game.Prefs;
            // Игра ещё не запущена (например, статический код до старта) — своё хранилище рядом с журналом.
            return s_fallback ??= new Preferences(Application.persistentDataPath);
        }
    }

    public static int GetInt(string key, int defaultValue = 0) => Prefs.GetInt(key, defaultValue);

    public static float GetFloat(string key, float defaultValue = 0f) => Prefs.GetFloat(key, defaultValue);

    public static string GetString(string key, string defaultValue = "") => Prefs.GetString(key, defaultValue ?? "");

    public static void SetInt(string key, int value) => Prefs.SetInt(key, value);

    public static void SetFloat(string key, float value) => Prefs.SetFloat(key, value);

    public static void SetString(string key, string value) => Prefs.SetString(key, value ?? "");

    public static bool HasKey(string key) => Prefs.HasKey(key);

    public static void DeleteKey(string key) => Prefs.DeleteKey(key);

    public static void DeleteAll() => Prefs.Clear();

    /// <summary>Записать на диск сейчас.</summary>
    public static void Save()
    {
        try
        {
            Prefs.Save();
        }
        catch (Exception exception)
        {
            Debug.LogWarning("PlayerPrefs.Save: " + exception.Message);
        }
    }
}
