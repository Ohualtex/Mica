using System.Drawing;
using DevExpress.XtraEditors;
using Mica.Data;
using Mica.Data.Repositories;
using Mica.Domain.Contracts;
using Mica.Services;
using Mica.Services.AI;
using Mica.Services.CodeWorkspace;
using Mica.Services.Export;
using Mica.Services.Localization;
using Mica.Services.Security;

namespace Mica.WinForms.Infrastructure;

/// <summary>
/// Composition root wiring SQLite persistence, domain services, localization, and BYOK AI providers.
/// </summary>
public sealed class WorkspaceShellContext : IDisposable
{
    private readonly HttpClient _httpClient;

    private WorkspaceShellContext(
        MicaDbContext dbContext,
        AppPreferences preferences,
        MicaThemeManager theme,
        ILocalizationService localization,
        ISpaceRepository spaces,
        IWorkspaceItemRepository items,
        IFileLinkRepository fileLinks,
        ITagRepository tags,
        IRelationRepository relations,
        IActivityLogRepository logs,
        IUnitOfWork unitOfWork,
        SpaceService spaceService,
        WorkspaceItemService itemService,
        FileLinkService fileLinkService,
        AiAssistantService aiService,
        MarkdownWorkspaceExporter markdownExporter,
        MarkdownImportService markdownImporter,
        CodebaseInspectorService codebaseInspector,
        HttpClient httpClient)
    {
        DbContext = dbContext;
        Preferences = preferences;
        Theme = theme;
        Localization = localization;
        Spaces = spaces;
        Items = items;
        FileLinks = fileLinks;
        Tags = tags;
        Relations = relations;
        Logs = logs;
        UnitOfWork = unitOfWork;
        SpaceService = spaceService;
        ItemService = itemService;
        FileLinkService = fileLinkService;
        AiService = aiService;
        MarkdownExporter = markdownExporter;
        MarkdownImporter = markdownImporter;
        CodebaseInspector = codebaseInspector;
        _httpClient = httpClient;
    }

    public MicaDbContext DbContext { get; }
    public AppPreferences Preferences { get; }
    public MicaThemeManager Theme { get; }
    public ILocalizationService Localization { get; }
    public ISpaceRepository Spaces { get; }
    public IWorkspaceItemRepository Items { get; }
    public IFileLinkRepository FileLinks { get; }
    public ITagRepository Tags { get; }
    public IRelationRepository Relations { get; }
    public IActivityLogRepository Logs { get; }
    public IUnitOfWork UnitOfWork { get; }
    public SpaceService SpaceService { get; }
    public WorkspaceItemService ItemService { get; }
    public FileLinkService FileLinkService { get; }
    public AiAssistantService AiService { get; }
    public MarkdownWorkspaceExporter MarkdownExporter { get; }
    public MarkdownImportService MarkdownImporter { get; }
    public CodebaseInspectorService CodebaseInspector { get; }

    public static WorkspaceShellContext CreateDefault()
    {
        var preferences = AppPreferences.Load();
        var theme = new MicaThemeManager(preferences.ThemeMode);
        var dbPath = Path.Combine(AppPreferences.GetAppDataDirectory(), "mica.db");
        var dbOptions = MicaDatabaseBootstrapper.CreateSqliteOptions(dbPath);
        var dbContext = new MicaDbContext(dbOptions);
        dbContext.Database.EnsureCreated();

        var localization = new LocalizationService();
        localization.SetLanguage(preferences.Language);

        var spaces = new EfSpaceRepository(dbContext);
        var items = new EfWorkspaceItemRepository(dbContext);
        var fileLinks = new EfFileLinkRepository(dbContext);
        var tags = new EfTagRepository(dbContext);
        var relations = new EfRelationRepository(dbContext);
        var logs = new EfActivityLogRepository(dbContext);
        var unitOfWork = new EfUnitOfWork(dbContext);

        var spaceService = new SpaceService(spaces, items, relations, logs, unitOfWork);
        var itemService = new WorkspaceItemService(items, spaces, tags, relations, logs, unitOfWork);
        var fileLinkService = new FileLinkService(
            fileLinks,
            items,
            spaces,
            new LocalFileSystemProbe(),
            logs,
            unitOfWork);

        var httpClient = new HttpClient { Timeout = TimeSpan.FromSeconds(45) };
        IAiProvider[] providers =
        [
            new GeminiAiProvider(httpClient),
            new OpenAiCompatibleProvider(httpClient)
        ];

        ISecretStore secretStore = OperatingSystem.IsWindows()
            ? new WindowsDpapiSecretStore()
            : new InMemorySecretStore();

        var aiService = new AiAssistantService(
            providers,
            secretStore,
            items,
            itemService,
            logs,
            unitOfWork);

        return new WorkspaceShellContext(
            dbContext,
            preferences,
            theme,
            localization,
            spaces,
            items,
            fileLinks,
            tags,
            relations,
            logs,
            unitOfWork,
            spaceService,
            itemService,
            fileLinkService,
            aiService,
            new MarkdownWorkspaceExporter(),
            new MarkdownImportService(itemService),
            new CodebaseInspectorService(),
            httpClient);
    }

    public static string? ResolveAppIconPath()
    {
        var iconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "mica.ico");
        return File.Exists(iconPath) ? iconPath : null;
    }

    public static Icon? LoadAppIcon()
    {
        var iconPath = ResolveAppIconPath();
        if (iconPath is not null)
        {
            return new Icon(iconPath, new Size(48, 48));
        }

        var exePath = Environment.ProcessPath;
        if (!string.IsNullOrWhiteSpace(exePath) && File.Exists(exePath))
        {
            return Icon.ExtractAssociatedIcon(exePath);
        }

        return null;
    }

    public void Dispose()
    {
        Theme.Dispose();
        DbContext.Dispose();
        _httpClient.Dispose();
    }
}

/// <summary>
/// Standardized DevExpress message wrappers for errors, warnings, and confirmations.
/// </summary>
public static class MicaDialogs
{
    public static void ShowInfo(IWin32Window owner, string title, string message)
        => XtraMessageBox.Show(owner, message, title, MessageBoxButtons.OK, MessageBoxIcon.Information);

    public static void ShowWarning(IWin32Window owner, string title, string message)
        => XtraMessageBox.Show(owner, message, title, MessageBoxButtons.OK, MessageBoxIcon.Warning);

    public static void ShowError(IWin32Window owner, string title, Exception ex)
        => XtraMessageBox.Show(owner, ex.Message, title, MessageBoxButtons.OK, MessageBoxIcon.Error);

    public static bool Confirm(IWin32Window owner, string title, string message)
        => XtraMessageBox.Show(owner, message, title, MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;
}
