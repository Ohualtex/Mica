using Mica.Domain.Entities;
using Mica.Domain.Enums;

namespace Mica.Domain.Contracts;

/// <summary>
/// Generic operation envelope returning success state, payload, and user-facing message.
/// </summary>
public sealed class OperationResult<T>
{
    private OperationResult(bool isSuccess, T? data, string message)
    {
        IsSuccess = isSuccess;
        Data = data;
        Message = message;
    }

    public bool IsSuccess { get; }

    public T? Data { get; }

    public string Message { get; }

    public static OperationResult<T> Ok(T data, string message = "Operation completed.")
        => new(true, data, message);

    public static OperationResult<T> Fail(string message)
        => new(false, default, message);
}

/// <summary>
/// Preview summary computed before deleting a space so the user can approve inheritance choices.
/// </summary>
public sealed record SpaceDeletePreview(
    Guid SpaceId,
    string SpaceName,
    Guid? DefaultTargetParentId,
    IReadOnlyList<Space> DirectChildSpaces,
    IReadOnlyList<WorkspaceItem> SolelyOwnedItems,
    IReadOnlyList<WorkspaceItem> SharedItems,
    IReadOnlyList<SpaceRelation> SemanticRelations);

/// <summary>
/// Explicit user choices confirming how children, items, and relations are handled on space deletion.
/// </summary>
public sealed record SpaceDeletePlan(
    Guid SpaceId,
    Guid? TargetSpaceIdForChildren,
    OrphanItemAction OrphanItemsAction,
    Guid? TargetSpaceIdForOrphanItems,
    SharedItemAction SharedItemsAction,
    Guid? TargetSpaceIdForSharedItems);

/// <summary>
/// Result of probing a physical file or folder path on disk.
/// </summary>
public sealed record FileProbeResult(
    bool Exists,
    bool IsDirectory,
    long? SizeBytes);

/// <summary>
/// Abstracts physical filesystem inspection so link verification can be unit-tested cleanly.
/// </summary>
public interface IFileSystemProbe
{
    FileProbeResult Probe(string path);
}

/// <summary>
/// Abstracts secure local storage for user-provided API keys and secrets.
/// </summary>
public interface ISecretStore
{
    Task SaveSecretAsync(string keyName, string secretValue, CancellationToken ct = default);

    Task<string?> GetSecretAsync(string keyName, CancellationToken ct = default);

    Task DeleteSecretAsync(string keyName, CancellationToken ct = default);
}

/// <summary>
/// Polymorphic AI execution request independent of underlying cloud provider.
/// </summary>
public sealed record AiRequest(
    AiTaskKind TaskKind,
    string Prompt,
    string ContextText,
    string ModelName,
    string ApiKey,
    string? CustomEndpoint = null);

/// <summary>
/// Represents a single actionable Kanban task proposed by the AI assistant before user confirmation.
/// </summary>
public sealed record AiSuggestedTask(
    string Title,
    WorkTaskPriority Priority,
    string Description);

/// <summary>
/// Represents a sandbox-checked workspace action proposed by the AI assistant (executed only after user approval).
/// </summary>
public sealed record AiProposedAction(
    string ActionType,
    string Summary,
    IReadOnlyDictionary<string, string> Parameters);

/// <summary>
/// Structured AI response containing generated answer and optional metadata, task, or workspace action suggestions.
/// </summary>
public sealed record AiResponse(
    string Content,
    IReadOnlyList<string> SuggestedTags,
    IReadOnlyList<string> SuggestedRelations,
    IReadOnlyList<AiSuggestedTask>? SuggestedTasks = null,
    IReadOnlyList<AiProposedAction>? ProposedActions = null);

/// <summary>
/// Polymorphic contract for BYOK AI providers (e.g., Gemini, OpenAI-compatible).
/// </summary>
public interface IAiProvider
{
    AiProviderKind ProviderKind { get; }

    string ProviderName { get; }

    string DefaultModel { get; }

    Task<AiResponse> ExecuteAsync(AiRequest request, CancellationToken ct = default);
}

/// <summary>
/// Polymorphic contract for exporting workspace entities into portable formats.
/// </summary>
public interface IWorkspaceExporter
{
    string FormatName { get; }

    string FileExtension { get; }

    string ExportItem(WorkspaceItem item, IReadOnlyList<string>? tagNames = null);

    string ExportSpace(Space space, IReadOnlyList<WorkspaceItem> items);
}

/// <summary>
/// Provides runtime UI localization with English as default and Turkish as selectable option.
/// </summary>
public interface ILocalizationService
{
    string CurrentLanguage { get; }

    IReadOnlyList<string> SupportedLanguages { get; }

    event EventHandler? LanguageChanged;

    void SetLanguage(string languageCode);

    string GetString(string key);
}
