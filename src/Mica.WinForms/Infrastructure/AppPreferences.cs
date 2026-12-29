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

    public WorkspacePermissionLevel PermissionLevel { get; set; } = WorkspacePermissionLevel.WorkspaceScoped;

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

/// <summary>
/// Persists window geometry, panel layout, active view/scope, editor mode, and open tabs
/// across application restarts in %LocalAppData%\Mica\session.json.
/// </summary>
public sealed class WorkspaceSessionState
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public int? WindowX { get; set; }
    public int? WindowY { get; set; }
    public int? WindowWidth { get; set; }
    public int? WindowHeight { get; set; }
    public bool IsMaximized { get; set; }

    public bool LeftSidebarVisible { get; set; } = true;
    public int LeftSidebarWidth { get; set; } = 248;
    public int LeftSidebarMode { get; set; }

    public bool RightAiPanelVisible { get; set; }
    public int RightAiPanelWidth { get; set; } = 340;

    public int ActiveViewMode { get; set; }
    public int ActiveScope { get; set; }
    public Guid? ActiveSpaceId { get; set; }
    public Guid? SelectedItemId { get; set; }
    public bool AllTabsClosed { get; set; }

    public List<Guid> OpenTabIds { get; set; } = [];
    public List<string> OpenFileTabs { get; set; } = [];
    public string? ActiveFilePath { get; set; }

    public int EditorDisplayMode { get; set; } = 1; // Split
    public bool EditorFocusMode { get; set; }

    public static WorkspaceSessionState? Load()
    {
        var path = GetSessionFilePath();
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            var json = File.ReadAllText(path);
            return JsonSerializer.Deserialize<WorkspaceSessionState>(json);
        }
        catch
        {
            return null;
        }
    }

    public void Save()
    {
        try
        {
            var path = GetSessionFilePath();
            File.WriteAllText(path, JsonSerializer.Serialize(this, JsonOptions));
        }
        catch
        {
            // Never block application shutdown on transient IO issues
        }
    }

    private static string GetSessionFilePath()
        => Path.Combine(AppPreferences.GetAppDataDirectory(), "session.json");
}
