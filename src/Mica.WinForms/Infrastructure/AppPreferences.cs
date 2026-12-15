using System.Text.Json;
using Mica.Domain.Enums;

namespace Mica.WinForms.Infrastructure;

/// <summary>
/// Persists non-sensitive user preferences (UI language, skin, AI provider metadata) locally.
/// API keys are never stored here; they are encrypted separately via Windows DPAPI.
/// </summary>
public sealed class AppPreferences
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public string Language { get; set; } = "en";

    public string ThemeSkin { get; set; } = "WXI";

    public AiProviderKind AiProvider { get; set; } = AiProviderKind.Gemini;

    public string AiModel { get; set; } = "gemini-2.5-flash";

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
            return JsonSerializer.Deserialize<AppPreferences>(json) ?? new AppPreferences();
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
