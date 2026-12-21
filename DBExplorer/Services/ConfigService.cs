using System.IO;
using System.Text.Json;
using DBExplorer.Models;

namespace DBExplorer.Services;

public sealed class ConfigService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    public string ConfigFilePath { get; }

    public ConfigService(string? customConfigPath = null)
    {
        if (!string.IsNullOrWhiteSpace(customConfigPath))
        {
            ConfigFilePath = customConfigPath;
        }
        else
        {
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            ConfigFilePath = Path.Combine(appData, "DBExplorer", "config.json");
        }
    }

    public AppConfig Load()
    {
        try
        {
            if (!File.Exists(ConfigFilePath))
            {
                var defaults = AppConfig.CreateDefault();
                Save(defaults);
                return defaults;
            }

            var json = File.ReadAllText(ConfigFilePath);
            var config = JsonSerializer.Deserialize<AppConfig>(json, JsonOptions) ?? AppConfig.CreateDefault();

            if (config.QueryTemplates is null || config.QueryTemplates.Count == 0)
            {
                config.QueryTemplates = AppConfig.CreateDefaultTemplates();
            }

            return config;
        }
        catch
        {
            return AppConfig.CreateDefault();
        }
    }

    public void Save(AppConfig config)
    {
        var dir = Path.GetDirectoryName(ConfigFilePath);
        if (!string.IsNullOrWhiteSpace(dir))
        {
            Directory.CreateDirectory(dir);
        }

        var json = JsonSerializer.Serialize(config, JsonOptions);
        File.WriteAllText(ConfigFilePath, json);
    }
}
