using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace OpenWithCleaner;

/// <summary>
/// Manages multi-language support via simple key=value .lang files.
/// Files are stored in a "lang" directory alongside the executable.
/// </summary>
public static class LanguageManager
{
    private static Dictionary<string, string> _strings = new(StringComparer.OrdinalIgnoreCase);
    private static string _langDir = ".";

    /// <summary>Currently loaded language code (e.g. "en", "zh").</summary>
    public static string CurrentLanguage { get; private set; } = "en";

    /// <summary>List of available language codes discovered in the lang directory.</summary>
    public static List<string> AvailableLanguages { get; private set; } = new();

    /// <summary>Fires after language is loaded. UI should refresh all text.</summary>
    public static event Action? LanguageChanged;

    /// <summary>
    /// Initialize the language manager. Call once at startup.
    /// </summary>
    public static void Initialize(string langDirectory)
    {
        _langDir = langDirectory;
        DiscoverLanguages();

        // Auto-detect system language
        var sysLang = System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
        if (AvailableLanguages.Contains(sysLang, StringComparer.OrdinalIgnoreCase))
            LoadLanguage(sysLang);
        else
            LoadLanguage("en");
    }

    /// <summary>
    /// Initialize with a forced language code (null or empty = auto-detect).
    /// </summary>
    public static void Initialize(string langDirectory, string? forceLang)
    {
        _langDir = langDirectory;
        DiscoverLanguages();

        if (!string.IsNullOrEmpty(forceLang) && AvailableLanguages.Contains(forceLang, StringComparer.OrdinalIgnoreCase))
            LoadLanguage(forceLang);
        else
            Initialize(langDirectory); // fall back to auto-detect
    }

    /// <summary>
    /// Load a language file by its code (e.g. "zh" → "zh.lang").
    /// </summary>
    public static void LoadLanguage(string code)
    {
        var path = Path.Combine(_langDir, code + ".lang");
        if (!File.Exists(path)) return;

        var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var line in File.ReadAllLines(path))
        {
            var trimmed = line.Trim();
            if (string.IsNullOrEmpty(trimmed)) continue;
            if (trimmed[0] == '#' || trimmed.StartsWith("//")) continue;

            var eq = trimmed.IndexOf('=');
            if (eq <= 0) continue;

            var key = trimmed.Substring(0, eq).Trim();
            var val = trimmed.Substring(eq + 1).Trim();
            val = val.Replace("\\n", "\r\n");
            dict[key] = val;
        }

        _strings = dict;
        CurrentLanguage = code;
        LanguageChanged?.Invoke();
    }

    /// <summary>
    /// Get a translated string by key. Falls back to the key itself if not found.
    /// </summary>
    public static string GetString(string key, params object?[] args)
    {
        if (_strings.TryGetValue(key, out var val))
        {
            if (args.Length > 0)
                return string.Format(val, args);
            return val;
        }
        return key;
    }

    private static void DiscoverLanguages()
    {
        if (!Directory.Exists(_langDir))
        {
            AvailableLanguages = new List<string>();
            return;
        }

        AvailableLanguages = Directory.GetFiles(_langDir, "*.lang")
            .Select(f => Path.GetFileNameWithoutExtension(f))
            .OrderBy(c => c)
            .ToList();
    }
}
