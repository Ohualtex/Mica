namespace Mica.Domain.Enums;

/// <summary>
/// Represents the optional task status of a workspace item.
/// </summary>
public enum WorkTaskStatus
{
    None = 0,
    Todo = 1,
    InProgress = 2,
    Done = 3
}

/// <summary>
/// Represents the priority level when an item is tracked as a task.
/// </summary>
public enum WorkTaskPriority
{
    Low = 0,
    Medium = 1,
    High = 2
}

/// <summary>
/// Tracks whether a linked physical file or folder is reachable on disk.
/// </summary>
public enum FileLinkStatus
{
    Active = 0,
    Detached = 1
}

/// <summary>
/// Defines how items belonging solely to a deleted space should be handled.
/// </summary>
public enum OrphanItemAction
{
    KeepUnassigned = 0,
    MoveToTargetSpace = 1,
    MoveToTrash = 2
}

/// <summary>
/// Defines how items belonging to both a deleted space and other spaces should be handled.
/// </summary>
public enum SharedItemAction
{
    UnlinkFromDeletedSpace = 0,
    ReassignToTargetSpace = 1
}

/// <summary>
/// Supported user-configured AI provider protocols.
/// </summary>
public enum AiProviderKind
{
    Gemini = 0,
    OpenAiCompatible = 1
}

/// <summary>
/// Supported AI assistant operations in the workspace.
/// </summary>
public enum AiTaskKind
{
    Summarize = 0,
    SuggestMetadata = 1,
    AskWorkspace = 2,
    Rewrite = 3,
    ExtractTasks = 4,
    AnalyzeCode = 5
}

/// <summary>
/// Controls what actions the AI assistant and Mica CLI are allowed to perform (Sandbox security policy).
/// </summary>
public enum WorkspacePermissionLevel
{
    /// <summary>Strictly read-only: AI and CLI can only read, search, summarize, and analyze.</summary>
    ReadOnly = 0,

    /// <summary>Confirmed workspace writes: can create/update notes, tasks, tags, and relations inside SQLite only.</summary>
    WorkspaceScoped = 1,

    /// <summary>Workspace writes plus isolated file exports strictly confined to %LocalAppData%\Mica\Sandbox\.</summary>
    SandboxExport = 2
}

/// <summary>
/// Categorizes auditable domain events stored in the activity log.
/// </summary>
public enum AuditActionType
{
    Created = 0,
    Updated = 1,
    SoftDeleted = 2,
    Restored = 3,
    PermanentlyDeleted = 4,
    SpaceDeletedWithInheritance = 5,
    FileRelinked = 6,
    FileDetached = 7,
    AiSuggestionApplied = 8,
    MarkdownExported = 9,
    MarkdownImported = 10
}
