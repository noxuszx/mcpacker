using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DrxPacker.Models;

public sealed class AppSettings
{
    private const string OldPagesPackUrl = "https://noxuszx.github.io/drx-mods-client/minecraft/pack.toml";
    private const string OldRawPackUrl = "https://raw.githubusercontent.com/noxuszx/drx-mods-client/main/minecraft/pack.toml";
    public const string DefaultPackUrl = "https://drx-mods-client.blankxv.workers.dev/minecraft/pack.toml";

    private static readonly string SettingsPath =
        Path.Combine(AppContext.BaseDirectory, "settings.json");

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public string MinecraftDir { get; set; } = string.Empty;
    public string LauncherPath { get; set; } = string.Empty;
    public string JavaPath { get; set; } = string.Empty;
    public string PackUrl { get; set; } = DefaultPackUrl;

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(SettingsPath))
            {
                var json = File.ReadAllText(SettingsPath);
                var settings = JsonSerializer.Deserialize<AppSettings>(json, JsonOpts) ?? new AppSettings();
                settings.MigratePackUrl();
                return settings;
            }
        }
        catch
        {
        }

        return new AppSettings();
    }

    private void MigratePackUrl()
    {
        if (
            string.IsNullOrWhiteSpace(PackUrl)
            || string.Equals(PackUrl, OldPagesPackUrl, StringComparison.OrdinalIgnoreCase)
            || string.Equals(PackUrl, OldRawPackUrl, StringComparison.OrdinalIgnoreCase)
        )
        {
            PackUrl = DefaultPackUrl;
        }
    }

    public void Save()
    {
        try
        {
            var json = JsonSerializer.Serialize(this, JsonOpts);
            File.WriteAllText(SettingsPath, json);
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException($"Failed to save settings: {ex.Message}", ex);
        }
    }
}
