using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DrxPacker;

/// <summary>
/// Persistent application settings, serialized to settings.json next to the exe.
/// </summary>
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
    public string PackUrl { get; set; } = DefaultPackUrl;

    /// <summary>
    /// Load settings from disk. Returns defaults if the file is missing or corrupt.
    /// </summary>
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
            // Corrupt file — fall through to defaults.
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

    /// <summary>
    /// Persist current settings to disk.
    /// </summary>
    public void Save()
    {
        try
        {
            var json = JsonSerializer.Serialize(this, JsonOpts);
            File.WriteAllText(SettingsPath, json);
        }
        catch (Exception ex)
        {
            // Caller should catch or the logger will pick this up.
            throw new InvalidOperationException($"Failed to save settings: {ex.Message}", ex);
        }
    }
}
