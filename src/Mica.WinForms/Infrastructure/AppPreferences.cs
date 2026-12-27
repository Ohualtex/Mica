using System.Text.Json;
using Mica.Domain.Enums;

namespace Mica.WinForms.Infrastructure;

/// <summary>
/// Controls whether Mica follows Windows Dark/Light mode or forces a specific Crystal Charcoal palette.
/// </summary>
public enum MicaThemeMode
{
    System = 0,
    Dark = 1,
    Light = 2
}

/// <summary>
/// Persists non-sensitive user preferences (UI language, theme mode, AI provider metadata) locally.
/// API keys are never stored here; they are encrypted separately via Windows DPAPI.
/// </summary>
public sealed class AppPreferences
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public string Language { get; set; } = "en";

    public MicaThemeMode ThemeMode { get; set; } = MicaThemeMode.System;

    public AiProviderKind AiProvider { get; set; } = AiProviderKind.Gemini;

    public string AiModel { get; set; } = "gemini-3.5-flash-lite";

    public string? AiCustomEndpoint { get; set; }

    public static string GetAppDataDirectory()
    {
        var dir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Mica");
        Directory.CreateDirectory(dir);
        return dir;
    }

    public static AppPreferences Load()
    {
        var path = GetSettingsFilePath();
        if (!File.Exists(path))
        {
            return new AppPreferences();
        }

        try
        {
            var json = File.ReadAllText(path);
            var prefs = JsonSerializer.Deserialize<AppPreferences>(json) ?? new AppPreferences();
            if (string.Equals(prefs.AiModel, "gemini-2.5-flash", StringComparison.OrdinalIgnoreCase))
            {
                prefs.AiModel = "gemini-3.5-flash-lite";
            }

            return prefs;
        }
        catch
        {
            return new AppPreferences();
        }
    }

    public void Save()
    {
        var path = GetSettingsFilePath();
        File.WriteAllText(path, JsonSerializer.Serialize(this, JsonOptions));
    }

    private static string GetSettingsFilePath()
        => Path.Combine(GetAppDataDirectory(), "settings.json");
}
