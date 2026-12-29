using Mica.Domain.Contracts;
using Mica.Domain.Entities;
using Mica.Domain.Enums;
using Mica.Domain.Exceptions;

namespace Mica.Services;

/// <summary>
/// Manages workspace items, multi-space memberships, tags, semantic relations, and trash operations.
/// </summary>
public sealed class WorkspaceItemService
{
    private readonly IWorkspaceItemRepository _items;
    private readonly ISpaceRepository _spaces;
    private readonly ITagRepository _tags;
    private readonly IRelationRepository _relations;
    private readonly IActivityLogRepository _logs;
    private readonly IUnitOfWork _unitOfWork;

    public WorkspaceItemService(
        IWorkspaceItemRepository items,
        ISpaceRepository spaces,
        ITagRepository tags,
        IRelationRepository relations,
        IActivityLogRepository logs,
        IUnitOfWork unitOfWork)
    {
        _items = items;
        _spaces = spaces;
        _tags = tags;
        _relations = relations;
        _logs = logs;
        _unitOfWork = unitOfWork;
    }

    public async Task<WorkspaceItem> CreateItemAsync(
        string title,
        string? contentMarkdown = null,
        Guid? initialSpaceId = null,
        CancellationToken ct = default)
    {
        if (initialSpaceId.HasValue)
        {
            _ = await _spaces.GetByIdAsync(initialSpaceId.Value, ct)
                ?? throw new EntityNotFoundException($"Space '{initialSpaceId.Value}' was not found.");
        }

        var item = new WorkspaceItem(title, contentMarkdown);
        await _items.AddAsync(item, ct);

        if (initialSpaceId.HasValue)
        {
            await _spaces.AddMembershipAsync(new SpaceItem(initialSpaceId.Value, item.Id), ct);
        }

        await _logs.AddAsync(new ActivityLog(AuditActionType.Created, nameof(WorkspaceItem), item.Id, $"Created item '{item.Title}'."), ct);
        await _unitOfWork.SaveChangesAsync(ct);
        return item;
    }

    public async Task<WorkspaceItem> UpdateContentAsync(
        Guid itemId,
        string title,
        string? contentMarkdown,
        CancellationToken ct = default)
    {
        var item = await RequireItemAsync(itemId, ct);
        item.UpdateContent(title, contentMarkdown);
        _items.Update(item);
        await _logs.AddAsync(new ActivityLog(AuditActionType.Updated, nameof(WorkspaceItem), item.Id, $"Updated item '{item.Title}'."), ct);
        await _unitOfWork.SaveChangesAsync(ct);
        return item;
    }

    public async Task<WorkspaceItem> ConfigureTaskAsync(
        Guid itemId,
        bool isTaskEnabled,
        WorkTaskStatus status,
        WorkTaskPriority priority,
        DateTime? dueDateUtc,
        CancellationToken ct = default)
    {
        var item = await RequireItemAsync(itemId, ct);

        if (!isTaskEnabled)
        {
            item.DisableTask();
        }
        else if (status == WorkTaskStatus.None)
        {
            item.EnableTask(priority, dueDateUtc);
        }
        else
        {
            item.UpdateTaskSchedule(priority, dueDateUtc);
            item.SetTaskStatus(status);
        }

        _items.Update(item);
        await _unitOfWork.SaveChangesAsync(ct);
        return item;
    }

    public async Task AssignToSpaceAsync(Guid itemId, Guid spaceId, bool isPinned = false, CancellationToken ct = default)
    {
        _ = await RequireItemAsync(itemId, ct);
        _ = await _spaces.GetByIdAsync(spaceId, ct)
            ?? throw new EntityNotFoundException($"Space '{spaceId}' was not found.");

        var existing = await _spaces.FindMembershipAsync(spaceId, itemId, ct);
        if (existing is not null)
        {
            throw new DuplicateRelationException("Item is already assigned to this space.");
        }

        await _spaces.AddMembershipAsync(new SpaceItem(spaceId, itemId, isPinned), ct);
        await _unitOfWork.SaveChangesAsync(ct);
    }

    public async Task RemoveFromSpaceAsync(Guid itemId, Guid spaceId, CancellationToken ct = default)
    {
        var membership = await _spaces.FindMembershipAsync(spaceId, itemId, ct)
            ?? throw new EntityNotFoundException("Space membership was not found.");

        _spaces.RemoveMembership(membership);
        await _unitOfWork.SaveChangesAsync(ct);
    }

    public async Task<Tag> AddTagAsync(Guid itemId, string tagName, string? colorHex = null, CancellationToken ct = default)
    {
        _ = await RequireItemAsync(itemId, ct);
        var normalized = tagName.Trim();
        if (string.IsNullOrWhiteSpace(normalized))
        {
            throw new ValidationException("Tag name cannot be empty.");
        }

        var tag = await _tags.FindByNameAsync(normalized, ct);
        if (tag is null)
        {
            tag = new Tag(normalized, colorHex);
            await _tags.AddAsync(tag, ct);
        }

        var existingLink = await _tags.FindItemTagAsync(itemId, tag.Id, ct);
        if (existingLink is null)
        {
            await _tags.AddItemTagAsync(new ItemTag(itemId, tag.Id), ct);
        }

        await _unitOfWork.SaveChangesAsync(ct);
        return tag;
    }

    public async Task RemoveTagAsync(Guid itemId, Guid tagId, CancellationToken ct = default)
    {
        var link = await _tags.FindItemTagAsync(itemId, tagId, ct)
            ?? throw new EntityNotFoundException("Item tag association was not found.");

        _tags.RemoveItemTag(link);
        await _unitOfWork.SaveChangesAsync(ct);
    }

    public async Task AddRelationAsync(Guid sourceItemId, Guid targetItemId, string label, CancellationToken ct = default)
    {
        _ = await RequireItemAsync(sourceItemId, ct);
        _ = await RequireItemAsync(targetItemId, ct);

        var existing = await _relations.FindItemRelationAsync(sourceItemId, targetItemId, label, ct);
        if (existing is not null)
        {
            throw new DuplicateRelationException("This semantic item relation already exists.");
        }

        await _relations.AddItemRelationAsync(new ItemRelation(sourceItemId, targetItemId, label), ct);
        await _unitOfWork.SaveChangesAsync(ct);
    }

    public async Task RemoveRelationAsync(Guid sourceItemId, Guid targetItemId, string label, CancellationToken ct = default)
    {
        var existing = await _relations.FindItemRelationAsync(sourceItemId, targetItemId, label, ct)
            ?? throw new EntityNotFoundException("The specified semantic item relation was not found.");

        _relations.RemoveItemRelation(existing);
        await _unitOfWork.SaveChangesAsync(ct);
    }

    public async Task SoftDeleteItemAsync(Guid itemId, CancellationToken ct = default)
    {
        var item = await RequireItemAsync(itemId, ct);
        item.MarkDeleted();
        _items.Update(item);
        await _logs.AddAsync(new ActivityLog(AuditActionType.SoftDeleted, nameof(WorkspaceItem), item.Id, $"Moved item '{item.Title}' to Trash."), ct);
        await _unitOfWork.SaveChangesAsync(ct);
    }

    public async Task RestoreItemAsync(Guid itemId, CancellationToken ct = default)
    {
        var item = await _items.GetByIdIncludingDeletedAsync(itemId, ct)
            ?? throw new EntityNotFoundException($"Item '{itemId}' was not found.");

        item.Restore();
        _items.Update(item);
        await _logs.AddAsync(new ActivityLog(AuditActionType.Restored, nameof(WorkspaceItem), item.Id, $"Restored item '{item.Title}'."), ct);
        await _unitOfWork.SaveChangesAsync(ct);
    }

    public async Task PermanentlyDeleteItemAsync(Guid itemId, CancellationToken ct = default)
    {
        var item = await _items.GetByIdIncludingDeletedAsync(itemId, ct)
            ?? throw new EntityNotFoundException($"Item '{itemId}' was not found.");

        _items.RemovePermanently(item);
        await _logs.AddAsync(new ActivityLog(AuditActionType.PermanentlyDeleted, nameof(WorkspaceItem), item.Id, $"Permanently deleted item '{item.Title}'."), ct);
        await _unitOfWork.SaveChangesAsync(ct);
    }

    private async Task<WorkspaceItem> RequireItemAsync(Guid itemId, CancellationToken ct)
        => await _items.GetByIdAsync(itemId, ct)
           ?? throw new EntityNotFoundException($"Workspace item '{itemId}' was not found.");
}
