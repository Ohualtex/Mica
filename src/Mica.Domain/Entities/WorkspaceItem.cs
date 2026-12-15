using Mica.Domain.Enums;
using Mica.Domain.Exceptions;

namespace Mica.Domain.Entities;

/// <summary>
/// Core workspace entity whose identity persists independently of physical files and spaces.
/// Supports notes, optional task tracking, multi-space memberships, and linked files.
/// </summary>
public class WorkspaceItem : BaseEntity
{
    protected WorkspaceItem()
    {
        Title = string.Empty;
        ContentMarkdown = string.Empty;
    }

    public WorkspaceItem(string title, string? contentMarkdown = null)
    {
        Title = RequireNonEmpty(title, nameof(Title), 200);
        ContentMarkdown = contentMarkdown?.Trim() ?? string.Empty;
        TaskStatus = WorkTaskStatus.None;
        Priority = WorkTaskPriority.Medium;
    }

    public string Title { get; private set; }

    public string ContentMarkdown { get; private set; }

    public bool IsTaskEnabled { get; private set; }

    public WorkTaskStatus TaskStatus { get; private set; }

    public WorkTaskPriority Priority { get; private set; }

    public DateTime? DueDateUtc { get; private set; }

    public ICollection<SpaceItem> SpaceItems { get; private set; } = new List<SpaceItem>();

    public ICollection<FileLink> FileLinks { get; private set; } = new List<FileLink>();

    public ICollection<ItemTag> ItemTags { get; private set; } = new List<ItemTag>();

    public ICollection<ItemRelation> OutgoingRelations { get; private set; } = new List<ItemRelation>();

    public ICollection<ItemRelation> IncomingRelations { get; private set; } = new List<ItemRelation>();

    public void UpdateContent(string title, string? contentMarkdown)
    {
        Title = RequireNonEmpty(title, nameof(Title), 200);
        ContentMarkdown = contentMarkdown?.Trim() ?? string.Empty;
        Touch();
    }

    public void EnableTask(
        WorkTaskPriority priority = WorkTaskPriority.Medium,
        DateTime? dueDateUtc = null,
        WorkTaskStatus initialStatus = WorkTaskStatus.Todo)
    {
        if (initialStatus == WorkTaskStatus.None)
        {
            throw new ValidationException("Enabled tasks must have an active status such as Todo, InProgress, or Done.");
        }

        IsTaskEnabled = true;
        Priority = priority;
        DueDateUtc = dueDateUtc;
        TaskStatus = initialStatus;
        Touch();
    }

    public void SetTaskStatus(WorkTaskStatus status)
    {
        if (!IsTaskEnabled && status != WorkTaskStatus.None)
        {
            IsTaskEnabled = true;
        }

        TaskStatus = status;
        if (status == WorkTaskStatus.None)
        {
            IsTaskEnabled = false;
        }

        Touch();
    }

    public void UpdateTaskSchedule(WorkTaskPriority priority, DateTime? dueDateUtc)
    {
        if (!IsTaskEnabled)
        {
            EnableTask(priority, dueDateUtc);
            return;
        }

        Priority = priority;
        DueDateUtc = dueDateUtc;
        Touch();
    }

    public void DisableTask()
    {
        IsTaskEnabled = false;
        TaskStatus = WorkTaskStatus.None;
        DueDateUtc = null;
        Touch();
    }

    /// <summary>
    /// Generates a clean single-line preview of the item's markdown content.
    /// </summary>
    public virtual string GetSummaryPreview(int maxLength = 140)
    {
        if (maxLength <= 0)
        {
            throw new ValidationException("Preview length must be positive.");
        }

        if (string.IsNullOrWhiteSpace(ContentMarkdown))
        {
            return string.Empty;
        }

        var singleLine = ContentMarkdown
            .Replace("\r\n", " ")
            .Replace('\n', ' ')
            .Replace('\r', ' ')
            .Trim();

        return singleLine.Length <= maxLength
            ? singleLine
            : string.Concat(singleLine.AsSpan(0, maxLength - 3), "...");
    }
}
