using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Mica.Data;
using Mica.Data.Repositories;
using Mica.Domain.Contracts;
using Mica.Domain.Entities;
using Mica.Domain.Enums;
using Mica.Domain.Exceptions;
using Mica.Services;
using Mica.Services.AI;
using Mica.Services.Export;
using Mica.Services.Security;

Console.OutputEncoding = Encoding.UTF8;

if (args.Length == 0 || args[0] is "-h" or "-help" or "--help" or "help" or "/?")
{
    PrintHelp();
    return 0;
}

var appDataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Mica");
Directory.CreateDirectory(appDataDir);

var cliPrefs = CliPreferences.Load(Path.Combine(appDataDir, "settings.json"));
var dbPath = Path.Combine(appDataDir, "mica.db");
var dbOptions = MicaDatabaseBootstrapper.CreateSqliteOptions(dbPath);
using var dbContext = new MicaDbContext(dbOptions);
dbContext.Database.EnsureCreated();

var spacesRepo = new EfSpaceRepository(dbContext);
var itemsRepo = new EfWorkspaceItemRepository(dbContext);
var fileLinksRepo = new EfFileLinkRepository(dbContext);
var tagsRepo = new EfTagRepository(dbContext);
var relationsRepo = new EfRelationRepository(dbContext);
var logsRepo = new EfActivityLogRepository(dbContext);
var unitOfWork = new EfUnitOfWork(dbContext);

var spaceService = new SpaceService(spacesRepo, itemsRepo, relationsRepo, logsRepo, unitOfWork);
var itemService = new WorkspaceItemService(itemsRepo, spacesRepo, tagsRepo, relationsRepo, logsRepo, unitOfWork);
var fileLinkService = new FileLinkService(fileLinksRepo, itemsRepo, spacesRepo, new LocalFileSystemProbe(), logsRepo, unitOfWork);

using var httpClient = new HttpClient { Timeout = TimeSpan.FromSeconds(45) };
IAiProvider[] providers = [new GeminiAiProvider(httpClient), new OpenAiCompatibleProvider(httpClient)];
ISecretStore secretStore = OperatingSystem.IsWindows()
    ? new WindowsDpapiSecretStore(Path.Combine(appDataDir, "secrets.dat"))
    : new InMemorySecretStore();
var aiService = new AiAssistantService(providers, secretStore, itemsRepo, itemService, logsRepo, unitOfWork);
var mdExporter = new MarkdownWorkspaceExporter();

var cmd = args[0].ToLowerInvariant();
try
{
    switch (cmd)
    {
        case "status":
            await RunStatusAsync();
            return 0;

        case "policy":
            RunPolicy();
            return 0;

        case "spaces":
            await RunSpacesAsync();
            return 0;

        case "list":
            await RunListAsync(args.Skip(1).ToArray());
            return 0;

        case "show":
            await RunShowAsync(args.Skip(1).ToArray());
            return 0;

        case "search":
            await RunSearchAsync(args.Skip(1).ToArray());
            return 0;

        case "new":
            await RunNewAsync(args.Skip(1).ToArray());
            return 0;

        case "link":
            await RunLinkAsync(args.Skip(1).ToArray());
            return 0;

        case "verify":
            await RunVerifyAsync();
            return 0;

        case "export":
            await RunExportAsync(args.Skip(1).ToArray());
            return 0;

        case "ai":
            await RunAiAsync(args.Skip(1).ToArray());
            return 0;

        case "open":
            RunOpenGui();
            return 0;

        default:
            Console.Error.WriteLine($"Unknown command '{cmd}'. Run 'mica --help' for usage.");
            return 1;
    }
}
catch (Exception ex) when (ex is ValidationException or EntityNotFoundException or AiProviderException or CycleDetectedException)
{
    Console.Error.WriteLine($"[Mica] {ex.Message}");
    return 1;
}

async Task RunStatusAsync()
{
    var spaces = await spacesRepo.ListAllAsync();
    var items = await itemsRepo.ListAllAsync();
    var trash = await itemsRepo.ListDeletedAsync();
    var tasks = items.Count(i => i.IsTaskEnabled);
    var links = await fileLinksRepo.ListAllAsync();
    var detached = links.Count(l => l.Status == FileLinkStatus.Detached);

    Console.WriteLine("Mica Workspace Status");
    Console.WriteLine("---------------------");
    Console.WriteLine($"Database        : {dbPath}");
    Console.WriteLine($"Security Policy : {cliPrefs.PermissionLevel}");
    Console.WriteLine($"Sandbox Folder  : {WorkspaceSandboxGuard.GetSandboxDirectory()}");
    Console.WriteLine($"Spaces          : {spaces.Count}");
    Console.WriteLine($"Items           : {items.Count} ({tasks} tasks)");
    Console.WriteLine($"File Links      : {links.Count} ({detached} detached)");
    Console.WriteLine($"Trash           : {trash.Count}");
    Console.WriteLine($"AI Provider     : {cliPrefs.AiProvider} ({cliPrefs.AiModel})");
}

void RunPolicy()
{
    Console.WriteLine($"Active Security Policy : {cliPrefs.PermissionLevel}");
    Console.WriteLine($"Workspace DB Writes    : {(WorkspaceSandboxGuard.CanWriteWorkspace(cliPrefs.PermissionLevel) ? "Allowed" : "Blocked (Read-Only)")}");
    Console.WriteLine($"Sandbox File Exports   : {(WorkspaceSandboxGuard.CanWriteSandboxFiles(cliPrefs.PermissionLevel) ? "Allowed (Sandbox only)" : "Blocked")}");
    Console.WriteLine($"Isolated Sandbox Dir   : {WorkspaceSandboxGuard.GetSandboxDirectory()}");
    Console.WriteLine("Change this anytime in Mica Desktop → Settings → AI & CLI Security Permission Level.");
}

async Task RunSpacesAsync()
{
    var tree = await spaceService.BuildSpaceTreeAsync();
    if (tree.Count == 0)
    {
        Console.WriteLine("(No spaces found)");
        return;
    }

    void PrintNode(SpaceTreeNode node, string indent)
    {
        Console.WriteLine($"{indent}- {node.Space.Name}");
        foreach (var child in node.Children)
        {
            PrintNode(child, indent + "  ");
        }
    }

    foreach (var root in tree)
    {
        PrintNode(root, string.Empty);
    }
}

async Task RunListAsync(string[] subArgs)
{
    var tasksOnly = subArgs.Contains("--tasks", StringComparer.OrdinalIgnoreCase);
    var spaceName = GetOption(subArgs, "--space");
    IReadOnlyList<WorkspaceItem> items;

    if (!string.IsNullOrWhiteSpace(spaceName))
    {
        var allSpaces = await spacesRepo.ListAllAsync();
        var match = allSpaces.FirstOrDefault(s => s.Name.Contains(spaceName, StringComparison.OrdinalIgnoreCase))
            ?? throw new EntityNotFoundException($"Space matching '{spaceName}' was not found.");
        items = await itemsRepo.GetBySpaceIdAsync(match.Id);
    }
    else
    {
        items = await itemsRepo.ListAllAsync();
    }

    var filtered = tasksOnly ? items.Where(i => i.IsTaskEnabled).ToList() : items.ToList();
    if (filtered.Count == 0)
    {
        Console.WriteLine("(No matching items)");
        return;
    }

    foreach (var item in filtered)
    {
        var badge = item.IsTaskEnabled ? $"[{item.TaskStatus}/{item.Priority}]" : "[Note]";
        Console.WriteLine($"{badge,-22} {item.Title}");
    }
}

async Task RunShowAsync(string[] subArgs)
{
    var query = string.Join(' ', subArgs).Trim();
    if (string.IsNullOrWhiteSpace(query))
    {
        throw new ValidationException("Usage: mica show \"Item Title\"");
    }

    var item = await FindItemByTitleAsync(query);
    Console.WriteLine($"# {item.Title}");
    Console.WriteLine($"Updated: {item.UpdatedAtUtc.ToLocalTime():yyyy-MM-dd HH:mm} | Task: {(item.IsTaskEnabled ? $"{item.TaskStatus} ({item.Priority})" : "No")}");
    Console.WriteLine(new string('-', 60));
    Console.WriteLine(item.ContentMarkdown);
}

async Task RunSearchAsync(string[] subArgs)
{
    var query = string.Join(' ', subArgs).Trim();
    if (string.IsNullOrWhiteSpace(query))
    {
        throw new ValidationException("Usage: mica search \"keyword\"");
    }

    var results = await itemsRepo.SearchAsync(query);
    if (results.Count == 0)
    {
        Console.WriteLine($"No matches for '{query}'.");
        return;
    }

    foreach (var item in results)
    {
        Console.WriteLine($"- {item.Title} :: {item.GetSummaryPreview(90)}");
    }
}

async Task RunNewAsync(string[] subArgs)
{
    WorkspaceSandboxGuard.EnsureWorkspaceWriteAllowed(cliPrefs.PermissionLevel, "mica new");
    var title = subArgs.FirstOrDefault(a => !a.StartsWith("--", StringComparison.Ordinal));
    if (string.IsNullOrWhiteSpace(title))
    {
        throw new ValidationException("Usage: mica new \"Title\" [--body \"...\"] [--space \"Name\"] [--task] [--priority High|Medium|Low]");
    }

    var body = GetOption(subArgs, "--body") ?? string.Empty;
    var spaceName = GetOption(subArgs, "--space");
    var isTask = subArgs.Contains("--task", StringComparer.OrdinalIgnoreCase);
    var priorityRaw = GetOption(subArgs, "--priority") ?? "Medium";

    Guid? spaceId = null;
    if (!string.IsNullOrWhiteSpace(spaceName))
    {
        var allSpaces = await spacesRepo.ListAllAsync();
        var sp = allSpaces.FirstOrDefault(s => s.Name.Contains(spaceName, StringComparison.OrdinalIgnoreCase))
            ?? throw new EntityNotFoundException($"Space matching '{spaceName}' was not found.");
        spaceId = sp.Id;
    }

    var created = await itemService.CreateItemAsync(title, body, spaceId);
    if (isTask)
    {
        var prio = Enum.TryParse<WorkTaskPriority>(priorityRaw, true, out var parsed) ? parsed : WorkTaskPriority.Medium;
        await itemService.ConfigureTaskAsync(created.Id, true, WorkTaskStatus.Todo, prio, null);
    }

    Console.WriteLine($"Created {(isTask ? "task" : "note")}: {created.Title} ({created.Id})");
}

async Task RunLinkAsync(string[] subArgs)
{
    WorkspaceSandboxGuard.EnsureWorkspaceWriteAllowed(cliPrefs.PermissionLevel, "mica link");
    var path = subArgs.FirstOrDefault(a => !a.StartsWith("--", StringComparison.Ordinal));
    if (string.IsNullOrWhiteSpace(path))
    {
        throw new ValidationException("Usage: mica link \"C:\\path\\to\\file\" [--item \"Title\"]");
    }

    Guid? itemId = null;
    var itemTitle = GetOption(subArgs, "--item");
    if (!string.IsNullOrWhiteSpace(itemTitle))
    {
        itemId = (await FindItemByTitleAsync(itemTitle)).Id;
    }

    var link = await fileLinkService.AttachPhysicalPathAsync(Path.GetFullPath(path), itemId, null);
    Console.WriteLine($"Linked (non-copying): {link.DisplayName} -> {link.OriginalPath}");
}

async Task RunVerifyAsync()
{
    var detached = await fileLinkService.VerifyAllLinksAsync();
    Console.WriteLine($"Link verification complete. Detached links: {detached}.");
}

async Task RunExportAsync(string[] subArgs)
{
    var title = subArgs.FirstOrDefault(a => !a.StartsWith("--", StringComparison.Ordinal));
    if (string.IsNullOrWhiteSpace(title))
    {
        throw new ValidationException("Usage: mica export \"Item Title\" [--out \"report.md\"]");
    }

    var item = await FindItemByTitleAsync(title);
    var detailed = await itemsRepo.GetDetailedByIdAsync(item.Id) ?? item;
    var requestedOut = GetOption(subArgs, "--out") ?? $"{SanitizeFileName(item.Title)}.md";
    var safePath = WorkspaceSandboxGuard.ResolveSafeSandboxFilePath(cliPrefs.PermissionLevel, requestedOut);

    var markdown = mdExporter.ExportItem(detailed);
    await File.WriteAllTextAsync(safePath, markdown, Encoding.UTF8);
    Console.WriteLine($"Exported safely inside sandbox: {safePath}");
}

async Task RunAiAsync(string[] subArgs)
{
    if (subArgs.Length < 2)
    {
        throw new ValidationException("Usage: mica ai ask \"question\" | mica ai summarize \"Item Title\"");
    }

    var subCmd = subArgs[0].ToLowerInvariant();
    var payload = string.Join(' ', subArgs.Skip(1)).Trim();

    if (subCmd == "ask")
    {
        var resp = await aiService.AskWorkspaceAsync(cliPrefs.AiProvider, payload, null, cliPrefs.AiModel, cliPrefs.AiCustomEndpoint);
        Console.WriteLine(resp.Content);
        return;
    }

    if (subCmd == "summarize")
    {
        var item = await FindItemByTitleAsync(payload);
        var resp = await aiService.RunOnItemAsync(cliPrefs.AiProvider, AiTaskKind.Summarize, item.Id, "Summarize this note concisely.", cliPrefs.AiModel, cliPrefs.AiCustomEndpoint);
        Console.WriteLine(resp.Content);
        return;
    }

    throw new ValidationException($"Unknown ai subcommand '{subCmd}'. Use 'ask' or 'summarize'.");
}

void RunOpenGui()
{
    var candidates = new[]
    {
        Path.Combine(AppContext.BaseDirectory, "Mica.WinForms.exe"),
        Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "Mica.WinForms", "bin", "Release", "net11.0-windows", "Mica.WinForms.exe")),
        Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "Mica.WinForms", "bin", "Debug", "net11.0-windows", "Mica.WinForms.exe"))
    };

    var exe = candidates.FirstOrDefault(File.Exists)
        ?? throw new EntityNotFoundException("Mica.WinForms.exe could not be located. Build Mica.WinForms first.");

    Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true });
    Console.WriteLine($"Launched Mica Desktop: {exe}");
}

async Task<WorkspaceItem> FindItemByTitleAsync(string query)
{
    var all = await itemsRepo.ListAllAsync();
    return all.FirstOrDefault(i => i.Title.Equals(query, StringComparison.OrdinalIgnoreCase))
        ?? all.FirstOrDefault(i => i.Title.Contains(query, StringComparison.OrdinalIgnoreCase))
        ?? throw new EntityNotFoundException($"No item matching '{query}' was found.");
}

static string? GetOption(string[] args, string flag)
{
    for (var i = 0; i < args.Length - 1; i++)
    {
        if (args[i].Equals(flag, StringComparison.OrdinalIgnoreCase))
        {
            return args[i + 1];
        }
    }

    return null;
}

static string SanitizeFileName(string name)
{
    var invalid = Path.GetInvalidFileNameChars();
    return string.Concat(name.Select(c => invalid.Contains(c) ? '_' : c));
}

static void PrintHelp()
{
    Console.WriteLine("""
    Mica CLI — Sandboxed Command-Line Interface for Mica Personal Workspace

    Usage:
      mica status                                      Show workspace, DB, AI, and sandbox summary
      mica policy                                      Show active security permission level & sandbox dir
      mica spaces                                      List space hierarchy tree
      mica list [--tasks] [--space "Name"]             List notes or Kanban tasks
      mica show "Item Title"                           Display full Markdown content of an item
      mica search "keyword"                            Search items across the workspace
      mica new "Title" [--body "..."] [--space "..."] [--task] [--priority High|Medium|Low]
      mica link "C:\path\to\file" [--item "Title"]     Attach a non-copying file/folder reference
      mica verify                                      Verify physical file links (detect Detached)
      mica export "Item Title" [--out "file.md"]       Export Markdown strictly inside Sandbox folder
      mica ai ask "question"                           Ask BYOK AI assistant across your workspace
      mica ai summarize "Item Title"                   Summarize a note using BYOK AI
      mica open                                        Launch Mica Desktop GUI
    """);
}

sealed class CliPreferences
{
    public AiProviderKind AiProvider { get; set; } = AiProviderKind.Gemini;
    public string AiModel { get; set; } = "gemini-3.5-flash-lite";
    public string? AiCustomEndpoint { get; set; }
    public WorkspacePermissionLevel PermissionLevel { get; set; } = WorkspacePermissionLevel.WorkspaceScoped;

    public static CliPreferences Load(string path)
    {
        if (!File.Exists(path))
        {
            return new CliPreferences();
        }

        try
        {
            return JsonSerializer.Deserialize<CliPreferences>(File.ReadAllText(path)) ?? new CliPreferences();
        }
        catch
        {
            return new CliPreferences();
        }
    }
}
