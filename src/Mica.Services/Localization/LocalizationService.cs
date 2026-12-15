using Mica.Domain.Contracts;

namespace Mica.Services.Localization;

/// <summary>
/// Runtime localization service defaulting to English ("en") with Turkish ("tr") support.
/// </summary>
public sealed class LocalizationService : ILocalizationService
{
    private static readonly IReadOnlyList<string> Languages = ["en", "tr"];

    private static readonly Dictionary<string, Dictionary<string, string>> Catalog = new(StringComparer.OrdinalIgnoreCase)
    {
        ["en"] = new(StringComparer.Ordinal)
        {
            ["App.Title"] = "Mica — Personal Workspace",
            ["Nav.AllItems"] = "All Items",
            ["Nav.Unassigned"] = "Unassigned Items",
            ["Nav.DetachedLinks"] = "Detached File Links",
            ["Nav.Trash"] = "Trash",
            ["Nav.Spaces"] = "Spaces",
            ["Empty.Headline"] = "This is your space.",
            ["Empty.Subtitle"] = "Start simply with a note or link an existing file without copying it.",
            ["Action.NewItem"] = "New Note / Item",
            ["Action.LinkFile"] = "Link File / Folder",
            ["Action.NewSpace"] = "New Space",
            ["Action.DeleteSpace"] = "Delete Space",
            ["Action.ExportMarkdown"] = "Export Markdown",
            ["Action.ImportMarkdown"] = "Import Markdown",
            ["Action.Settings"] = "Settings",
            ["Action.Relink"] = "Relink File",
            ["Action.Restore"] = "Restore",
            ["View.Editor"] = "Editor View",
            ["View.Grid"] = "Table View",
            ["View.Board"] = "Task Board",
            ["Status.Detached"] = "File missing (Detached)",
            ["Status.Active"] = "Linked",
            ["Ai.PanelTitle"] = "AI Assistant (BYOK)",
            ["Ai.Summarize"] = "Summarize",
            ["Ai.SuggestTags"] = "Suggest Tags",
            ["Ai.Ask"] = "Ask Workspace",
            ["Ai.ApplySelected"] = "Apply Selected",
            ["Settings.Language"] = "Language",
            ["Settings.AiProvider"] = "AI Provider",
            ["Settings.ApiKey"] = "API Key (stored locally with Windows DPAPI)",
            ["DeleteSpace.Title"] = "Confirm Space Deletion & Inheritance",
            ["DeleteSpace.Warning"] = "Child spaces will survive and inherit your chosen location."
        },
        ["tr"] = new(StringComparer.Ordinal)
        {
            ["App.Title"] = "Mica — Kişisel Çalışma Alanı",
            ["Nav.AllItems"] = "Tüm Öğeler",
            ["Nav.Unassigned"] = "Alansız Öğeler",
            ["Nav.DetachedLinks"] = "Kopuk Dosya Bağları",
            ["Nav.Trash"] = "Çöp Kutusu",
            ["Nav.Spaces"] = "Alanlar",
            ["Empty.Headline"] = "Burası senin alanın.",
            ["Empty.Subtitle"] = "Doğrudan bir notla sade başla veya mevcut bir dosyayı kopyalamadan bağla.",
            ["Action.NewItem"] = "Yeni Not / Öğe",
            ["Action.LinkFile"] = "Dosya / Klasör Bağla",
            ["Action.NewSpace"] = "Yeni Alan",
            ["Action.DeleteSpace"] = "Alanı Sil",
            ["Action.ExportMarkdown"] = "Markdown Dışa Aktar",
            ["Action.ImportMarkdown"] = "Markdown İçe Aktar",
            ["Action.Settings"] = "Ayarlar",
            ["Action.Relink"] = "Yeniden Bağla",
            ["Action.Restore"] = "Geri Yükle",
            ["View.Editor"] = "Editör Görünümü",
            ["View.Grid"] = "Tablo Görünümü",
            ["View.Board"] = "Görev Panosu",
            ["Status.Detached"] = "Dosya bulunamadı (Kopuk Bağ)",
            ["Status.Active"] = "Bağlı",
            ["Ai.PanelTitle"] = "AI Asistanı (Kendi API'n)",
            ["Ai.Summarize"] = "Özetle",
            ["Ai.SuggestTags"] = "Etiket Öner",
            ["Ai.Ask"] = "Çalışma Alanına Sor",
            ["Ai.ApplySelected"] = "Seçilenleri Uygula",
            ["Settings.Language"] = "Dil",
            ["Settings.AiProvider"] = "AI Sağlayıcısı",
            ["Settings.ApiKey"] = "API Anahtarı (Windows DPAPI ile yerelde şifrelenir)",
            ["DeleteSpace.Title"] = "Alan Silme ve Miras Onayı",
            ["DeleteSpace.Warning"] = "Alt alanlar silinmez; seçtiğin konuma mirasla taşınır."
        }
    };

    public string CurrentLanguage { get; private set; } = "en";

    public IReadOnlyList<string> SupportedLanguages => Languages;

    public event EventHandler? LanguageChanged;

    public void SetLanguage(string languageCode)
    {
        var normalized = string.IsNullOrWhiteSpace(languageCode) ? "en" : languageCode.Trim().ToLowerInvariant();
        if (!Catalog.ContainsKey(normalized))
        {
            normalized = "en";
        }

        if (string.Equals(CurrentLanguage, normalized, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        CurrentLanguage = normalized;
        LanguageChanged?.Invoke(this, EventArgs.Empty);
    }

    public string GetString(string key)
    {
        if (Catalog.TryGetValue(CurrentLanguage, out var activeMap) && activeMap.TryGetValue(key, out var localized))
        {
            return localized;
        }

        return Catalog["en"].TryGetValue(key, out var fallback) ? fallback : key;
    }
}
