using System;
using System.Configuration;
using System.Reflection;

namespace OpenWithCleaner;

public static class SettingsManager
{
    private static Configuration? _config;

    public static void Initialize(string settingsDir)
    {
        try
        {
            // Point to the exe's .config file
            var configPath = AppDomain.CurrentDomain.SetupInformation.ConfigurationFile;
            if (string.IsNullOrEmpty(configPath))
                configPath = Assembly.GetExecutingAssembly().Location + ".config";

            var fileMap = new ExeConfigurationFileMap { ExeConfigFilename = configPath };
            _config = ConfigurationManager.OpenMappedExeConfiguration(fileMap, ConfigurationUserLevel.None);
        }
        catch
        {
            _config = null;
        }
    }

    public static string? LoadLanguage()
    {
        try
        {
            if (_config == null) return null;
            var section = _config.AppSettings;
            var setting = section.Settings["lang"];
            return setting?.Value;
        }
        catch
        {
            return null;
        }
    }

    public static void SaveLanguage(string langCode)
    {
        try
        {
            if (_config == null) return;
            var section = _config.AppSettings;
            if (section.Settings["lang"] == null)
                section.Settings.Add("lang", langCode);
            else
                section.Settings["lang"].Value = langCode;
            _config.Save(ConfigurationSaveMode.Modified);
        }
        catch
        {
            // Silently fail — don't crash if config is read-only
        }
    }
}
