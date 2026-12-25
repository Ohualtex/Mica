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
            ["Nav.Workspace"] = "Workspace",
            ["Nav.AllItems"] = "All Items",
            ["Nav.Unassigned"] = "Unassigned Items",
            ["Nav.DetachedLinks"] = "Detached File Links",
            ["Nav.Trash"] = "Trash",
            ["Nav.Spaces"] = "Spaces",
            ["Empty.Headline"] = "This is your space.",
            ["Empty.Subtitle"] = "Start simply with a note or link an existing file without copying it.",
            ["Action.NewItem"] = "New Note / Item",
            ["Action.LinkFile"] = "Link File / Folder",
            ["Action.LinkFolder"] = "Link Folder",
            ["Action.NewSpace"] = "New Space",
            ["Action.NewSubspace"] = "New Subspace",
            ["Action.RenameSpace"] = "Rename",
            ["Action.DeleteSpace"] = "Delete Space",
            ["Action.ExportMarkdown"] = "Export Markdown",
            ["Action.ImportMarkdown"] = "Import Markdown",
            ["Action.Settings"] = "Settings",
            ["Action.Save"] = "Save",
            ["Action.Cancel"] = "Cancel",
            ["Action.Confirm"] = "Confirm",
            ["Action.Delete"] = "Move to Trash",
            ["Action.DeleteForever"] = "Delete Permanently",
            ["Action.Relink"] = "Relink File",
            ["Action.VerifyLinks"] = "Verify Links",
            ["Action.OpenFile"] = "Open",
            ["Action.Restore"] = "Restore",
            ["Action.ToggleContextPanel"] = "Context & AI",
            ["Action.SearchPlaceholder"] = "Search items, notes, or tags...",
            ["View.Editor"] = "Editor View",
            ["View.Grid"] = "Table View",
            ["View.Board"] = "Task Board",
            ["Editor.Title"] = "Title",
            ["Editor.TitlePlaceholder"] = "Give this item a clear title...",
            ["Editor.ContentPlaceholder"] = "Write notes in plain text or Markdown...",
            ["Editor.TaskToggle"] = "Track as Task",
            ["Editor.Status"] = "Status",
            ["Editor.Priority"] = "Priority",
            ["Editor.DueDate"] = "Due Date",
            ["Editor.Tags"] = "Tags",
            ["Editor.AddTag"] = "Add Tag",
            ["Col.Title"] = "Title",
            ["Col.Preview"] = "Preview",
            ["Col.Task"] = "Task",
            ["Col.Status"] = "Status",
            ["Col.Priority"] = "Priority",
            ["Col.DueDate"] = "Due Date",
            ["Col.Updated"] = "Updated",
            ["Status.Detached"] = "File missing (Detached)",
            ["Status.Active"] = "Linked",
            ["Panel.ContextTab"] = "Context & Files",
            ["Panel.AiTab"] = "AI Assistant",
            ["Panel.ActivityTab"] = "Activity Log",
            ["Panel.SpacesSection"] = "Space Memberships",
            ["Panel.AddToSpace"] = "Assign to Space",
            ["Panel.RemoveFromSpace"] = "Remove",
            ["Panel.FilesSection"] = "Physical File Links",
            ["Panel.RelationsSection"] = "Semantic Relations",
            ["Panel.AddRelation"] = "Link Item",
            ["Ai.PanelTitle"] = "AI Assistant (BYOK)",
            ["Ai.Summarize"] = "Summarize Item",
            ["Ai.SuggestTags"] = "Suggest Tags",
            ["Ai.Ask"] = "Ask Workspace",
            ["Ai.PromptPlaceholder"] = "Ask a question across your workspace...",
            ["Ai.ApplySelected"] = "Apply Selected Tags",
            ["Ai.NoKeyHint"] = "Configure your own Gemini or OpenAI-compatible API key in Settings.",
            ["Settings.Title"] = "Mica Settings",
            ["Settings.Language"] = "Interface Language",
            ["Settings.Theme"] = "Appearance Mode",
            ["Settings.ThemeSystem"] = "Follow System (Windows)",
            ["Settings.ThemeDark"] = "Dark (Crystal Charcoal)",
            ["Settings.ThemeLight"] = "Light (Crystal Charcoal)",
            ["Settings.AiProvider"] = "AI Provider",
            ["Settings.AiModel"] = "Model Name",
            ["Settings.AiEndpoint"] = "Custom Endpoint (optional)",
            ["Settings.ApiKey"] = "API Key (encrypted locally via Windows DPAPI)",
            ["Settings.ClearKey"] = "Clear Saved Key",
            ["SpaceDialog.NewTitle"] = "Create Space",
            ["SpaceDialog.RenameTitle"] = "Rename Space",
            ["SpaceDialog.Name"] = "Space Name",
            ["SpaceDialog.Description"] = "Description (optional)",
            ["DeleteSpace.Title"] = "Confirm Space Deletion & Inheritance",
            ["DeleteSpace.Warning"] = "Child spaces will survive and inherit your chosen parent location.",
            ["DeleteSpace.ChildrenTarget"] = "Move child spaces to:",
            ["DeleteSpace.OrphanRule"] = "Items belonging only to this space:",
            ["DeleteSpace.SharedRule"] = "Items also belonging to other spaces:",
            ["DeleteSpace.RootOption"] = "(Top Level / Root)",
            ["DeleteSpace.OrphanKeep"] = "Keep as Unassigned Items",
            ["DeleteSpace.OrphanMove"] = "Move to Target Space",
            ["DeleteSpace.OrphanTrash"] = "Move Items to Trash",
            ["DeleteSpace.SharedUnlink"] = "Keep other memberships, unlink only from this space",
            ["DeleteSpace.SharedReassign"] = "Keep other memberships and reassign this link to target space",
            ["RelationDialog.Title"] = "Create Semantic Relation",
            ["RelationDialog.Target"] = "Target Item",
            ["RelationDialog.Label"] = "Relation Label (e.g., reference, depends on, follow-up)",
            ["SpaceRelationDialog.Title"] = "Link Related Space",
            ["SpaceRelationDialog.Target"] = "Target Space",
            ["Panel.SpaceRelationsSection"] = "Related Spaces",
            ["Action.LinkRelatedSpace"] = "Link Related Space",
            ["Action.MoveToRoot"] = "Move to Top Level",
            ["Editor.ModeEdit"] = "Edit",
            ["Editor.ModeSplit"] = "Split",
            ["Editor.ModePreview"] = "Preview",
            ["Editor.FocusMode"] = "Focus",
            ["Editor.AutoSaved"] = "Auto-saved",
            ["Editor.Saving"] = "Saving...",
            ["Editor.Unsaved"] = "Unsaved",
            ["Editor.DetachedBanner"] = "Physical file missing on disk. Your notes and relations are preserved."
        },
        ["tr"] = new(StringComparer.Ordinal)
        {
            ["App.Title"] = "Mica — Kişisel Çalışma Alanı",
            ["Nav.Workspace"] = "Çalışma Alanı",
            ["Nav.AllItems"] = "Tüm Öğeler",
            ["Nav.Unassigned"] = "Alansız Öğeler",
            ["Nav.DetachedLinks"] = "Kopuk Dosya Bağları",
            ["Nav.Trash"] = "Çöp Kutusu",
            ["Nav.Spaces"] = "Alanlar",
            ["Empty.Headline"] = "Burası senin alanın.",
            ["Empty.Subtitle"] = "Doğrudan bir notla sade başla veya mevcut bir dosyayı kopyalamadan bağla.",
            ["Action.NewItem"] = "Yeni Not / Öğe",
            ["Action.LinkFile"] = "Dosya / Klasör Bağla",
            ["Action.LinkFolder"] = "Klasör Bağla",
            ["Action.NewSpace"] = "Yeni Alan",
            ["Action.NewSubspace"] = "Alt Alan Ekle",
            ["Action.RenameSpace"] = "Yeniden Adlandır",
            ["Action.DeleteSpace"] = "Alanı Sil",
            ["Action.ExportMarkdown"] = "Markdown Dışa Aktar",
            ["Action.ImportMarkdown"] = "Markdown İçe Aktar",
            ["Action.Settings"] = "Ayarlar",
            ["Action.Save"] = "Kaydet",
            ["Action.Cancel"] = "İptal",
            ["Action.Confirm"] = "Onayla",
            ["Action.Delete"] = "Çöp Kutusuna Taşı",
            ["Action.DeleteForever"] = "Kalıcı Olarak Sil",
            ["Action.Relink"] = "Yeniden Bağla",
            ["Action.VerifyLinks"] = "Bağları Doğrula",
            ["Action.OpenFile"] = "Aç",
            ["Action.Restore"] = "Geri Yükle",
            ["Action.ToggleContextPanel"] = "Bağlam & AI",
            ["Action.SearchPlaceholder"] = "Öğe, not veya etiket ara...",
            ["View.Editor"] = "Editör Görünümü",
            ["View.Grid"] = "Tablo Görünümü",
            ["View.Board"] = "Görev Panosu",
            ["Editor.Title"] = "Başlık",
            ["Editor.TitlePlaceholder"] = "Bu öğeye net bir başlık ver...",
            ["Editor.ContentPlaceholder"] = "Notlarını düz metin veya Markdown olarak yaz...",
            ["Editor.TaskToggle"] = "Görev Olarak Takip Et",
            ["Editor.Status"] = "Durum",
            ["Editor.Priority"] = "Öncelik",
            ["Editor.DueDate"] = "Son Tarih",
            ["Editor.Tags"] = "Etiketler",
            ["Editor.AddTag"] = "Etiket Ekle",
            ["Col.Title"] = "Başlık",
            ["Col.Preview"] = "Önizleme",
            ["Col.Task"] = "Görev",
            ["Col.Status"] = "Durum",
            ["Col.Priority"] = "Öncelik",
            ["Col.DueDate"] = "Son Tarih",
            ["Col.Updated"] = "Güncellendi",
            ["Status.Detached"] = "Dosya bulunamadı (Kopuk Bağ)",
            ["Status.Active"] = "Bağlı",
            ["Panel.ContextTab"] = "Bağlam & Dosyalar",
            ["Panel.AiTab"] = "AI Asistanı",
            ["Panel.ActivityTab"] = "İşlem Kaydı",
            ["Panel.SpacesSection"] = "Alan Üyelikleri",
            ["Panel.AddToSpace"] = "Alana Ata",
            ["Panel.RemoveFromSpace"] = "Çıkar",
            ["Panel.FilesSection"] = "Fiziksel Dosya Bağları",
            ["Panel.RelationsSection"] = "Anlamsal İlişkiler",
            ["Panel.AddRelation"] = "Öğe Bağla",
            ["Ai.PanelTitle"] = "AI Asistanı (Kendi API'n)",
            ["Ai.Summarize"] = "Öğeyi Özetle",
            ["Ai.SuggestTags"] = "Etiket Öner",
            ["Ai.Ask"] = "Çalışma Alanına Sor",
            ["Ai.PromptPlaceholder"] = "Çalışma alanın hakkında bir soru sor...",
            ["Ai.ApplySelected"] = "Seçilen Etiketleri Uygula",
            ["Ai.NoKeyHint"] = "Ayarlar'dan kendi Gemini veya OpenAI uyumlu API anahtarını tanımla.",
            ["Settings.Title"] = "Mica Ayarları",
            ["Settings.Language"] = "Arayüz Dili",
            ["Settings.Theme"] = "Görünüm Modu",
            ["Settings.ThemeSystem"] = "Sistem Ayarını İzle (Windows)",
            ["Settings.ThemeDark"] = "Koyu (Crystal Charcoal)",
            ["Settings.ThemeLight"] = "Açık (Crystal Charcoal)",
            ["Settings.AiProvider"] = "AI Sağlayıcısı",
            ["Settings.AiModel"] = "Model Adı",
            ["Settings.AiEndpoint"] = "Özel Endpoint (isteğe bağlı)",
            ["Settings.ApiKey"] = "API Anahtarı (Windows DPAPI ile yerelde şifrelenir)",
            ["Settings.ClearKey"] = "Kayıtlı Anahtarı Sil",
            ["SpaceDialog.NewTitle"] = "Yeni Alan Oluştur",
            ["SpaceDialog.RenameTitle"] = "Alanı Yeniden Adlandır",
            ["SpaceDialog.Name"] = "Alan Adı",
            ["SpaceDialog.Description"] = "Açıklama (isteğe bağlı)",
            ["DeleteSpace.Title"] = "Alan Silme ve Miras Onayı",
            ["DeleteSpace.Warning"] = "Alt alanlar silinmez; seçtiğin konuma mirasla taşınır.",
            ["DeleteSpace.ChildrenTarget"] = "Alt alanları şuraya taşı:",
            ["DeleteSpace.OrphanRule"] = "Yalnızca bu alana bağlı öğeler:",
            ["DeleteSpace.SharedRule"] = "Başka alanlara da üye öğeler:",
            ["DeleteSpace.RootOption"] = "(En Üst Düzey / Kök)",
            ["DeleteSpace.OrphanKeep"] = "Alansız Öğe Olarak Koru",
            ["DeleteSpace.OrphanMove"] = "Hedef Alana Taşı",
            ["DeleteSpace.OrphanTrash"] = "Öğeleri Çöp Kutusuna Taşı",
            ["DeleteSpace.SharedUnlink"] = "Diğer üyelikleri koru, sadece bu alandan ayır",
            ["DeleteSpace.SharedReassign"] = "Diğer üyelikleri koru ve bu bağı hedef alana aktar",
            ["RelationDialog.Title"] = "Anlamsal İlişki Kur",
            ["RelationDialog.Target"] = "Hedef Öğe",
            ["RelationDialog.Label"] = "İlişki Etiketi (örn. referans, devamı, ilgili)",
            ["SpaceRelationDialog.Title"] = "İlişkili Alan Bağla",
            ["SpaceRelationDialog.Target"] = "Hedef Alan",
            ["Panel.SpaceRelationsSection"] = "İlişkili Alanlar",
            ["Action.LinkRelatedSpace"] = "İlişkili Alan Bağla",
            ["Action.MoveToRoot"] = "En Üst Düzeye Taşı",
            ["Editor.ModeEdit"] = "Yaz",
            ["Editor.ModeSplit"] = "Bölünmüş",
            ["Editor.ModePreview"] = "Önizleme",
            ["Editor.FocusMode"] = "Odak",
            ["Editor.AutoSaved"] = "Otomatik kaydedildi",
            ["Editor.Saving"] = "Kaydediliyor...",
            ["Editor.Unsaved"] = "Kaydedilmedi",
            ["Editor.DetachedBanner"] = "Diskteki dosya bulunamadı. Notların ve ilişkilerin güvenle korundu."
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
