using Mica.Domain.Contracts;
using Mica.Domain.Entities;
using Mica.Domain.Enums;
using Mica.Domain.Exceptions;

namespace Mica.Services;

/// <summary>
/// Represents an in-memory tree node for hierarchical UI binding.
/// </summary>
public sealed class SpaceTreeNode
{
    public SpaceTreeNode(Space space)
    {
        Space = space;
    }

    public Space Space { get; }

    public List<SpaceTreeNode> Children { get; } = new();
}

/// <summary>
/// Manages hierarchical spaces, cycle prevention, semantic links, and safe inheritance-based deletion.
/// </summary>
public sealed class SpaceService
{
    private readonly ISpaceRepository _spaces;
    private readonly IWorkspaceItemRepository _items;
    private readonly IRelationRepository _relations;
    private readonly IActivityLogRepository _logs;
    private readonly IUnitOfWork _unitOfWork;

    public SpaceService(
        ISpaceRepository spaces,
        IWorkspaceItemRepository items,
        IRelationRepository relations,
        IActivityLogRepository logs,
        IUnitOfWork unitOfWork)
    {
        _spaces = spaces;
        _items = items;
        _relations = relations;
        _logs = logs;
        _unitOfWork = unitOfWork;
    }

    public async Task<Space> CreateSpaceAsync(
        string name,
        Guid? parentSpaceId = null,
        string? description = null,
        string? colorHex = null,
        string? iconKey = null,
        CancellationToken ct = default)
    {
        if (parentSpaceId.HasValue)
        {
            _ = await RequireSpaceAsync(parentSpaceId.Value, ct);
        }

        var space = new Space(name, parentSpaceId, description, colorHex, iconKey);
        await _spaces.AddAsync(space, ct);
        await _logs.AddAsync(new ActivityLog(AuditActionType.Created, nameof(Space), space.Id, $"Created space '{space.Name}'."), ct);
        await _unitOfWork.SaveChangesAsync(ct);
        return space;
    }

    public async Task<Space> RenameSpaceAsync(Guid spaceId, string newName, CancellationToken ct = default)
    {
        var space = await RequireSpaceAsync(spaceId, ct);
        space.Rename(newName);
        _spaces.Update(space);
        await _logs.AddAsync(new ActivityLog(AuditActionType.Updated, nameof(Space), space.Id, $"Renamed space to '{space.Name}'."), ct);
        await _unitOfWork.SaveChangesAsync(ct);
        return space;
    }

    public async Task<Space> UpdateAppearanceAsync(
        Guid spaceId,
        string? description,
        string? colorHex,
        string? iconKey,
        CancellationToken ct = default)
    {
        var space = await RequireSpaceAsync(spaceId, ct);
        space.UpdateAppearance(description, colorHex, iconKey);
        _spaces.Update(space);
        await _unitOfWork.SaveChangesAsync(ct);
        return space;
    }

    public async Task MoveSpaceAsync(Guid spaceId, Guid? newParentSpaceId, CancellationToken ct = default)
    {
        var allSpaces = await _spaces.ListAllAsync(ct);
        var byId = allSpaces.ToDictionary(s => s.Id);

        if (!byId.TryGetValue(spaceId, out var space))
        {
            throw new EntityNotFoundException($"Space '{spaceId}' was not found.");
        }

        if (newParentSpaceId.HasValue)
        {
            if (!byId.ContainsKey(newParentSpaceId.Value))
            {
                throw new EntityNotFoundException($"Target parent space '{newParentSpaceId.Value}' was not found.");
            }

            EnsureNoCycle(spaceId, newParentSpaceId.Value, byId);
        }

        space.AssignParent(newParentSpaceId);
        _spaces.Update(space);
        await _logs.AddAsync(new ActivityLog(AuditActionType.Updated, nameof(Space), space.Id, $"Moved space '{space.Name}'."), ct);
        await _unitOfWork.SaveChangesAsync(ct);
    }

    public async Task<IReadOnlyList<SpaceTreeNode>> BuildSpaceTreeAsync(CancellationToken ct = default)
    {
        var allSpaces = await _spaces.ListAllAsync(ct);
        var nodes = allSpaces
            .OrderBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToDictionary(s => s.Id, s => new SpaceTreeNode(s));

        var roots = new List<SpaceTreeNode>();
        foreach (var node in nodes.Values)
        {
            if (node.Space.ParentSpaceId.HasValue &&
                nodes.TryGetValue(node.Space.ParentSpaceId.Value, out var parentNode))
            {
                parentNode.Children.Add(node);
            }
            else
            {
                roots.Add(node);
            }
        }

        return roots;
    }

    public async Task<SpaceDeletePreview> BuildDeletePreviewAsync(Guid spaceId, CancellationToken ct = default)
    {
        var space = await RequireSpaceAsync(spaceId, ct);
        var children = await _spaces.GetChildrenAsync(spaceId, ct);
        var memberships = await _spaces.GetMembershipsBySpaceIdAsync(spaceId, ct);
        var itemIds = memberships.Select(m => m.ItemId).Distinct().ToList();
        var membershipCounts = await _spaces.GetMembershipCountsForItemsAsync(itemIds, ct);

        var solelyOwned = new List<WorkspaceItem>();
        var shared = new List<WorkspaceItem>();

        foreach (var itemId in itemIds)
        {
            var item = await _items.GetByIdAsync(itemId, ct);
            if (item is null)
            {
                continue;
            }

            var count = membershipCounts.GetValueOrDefault(itemId, 1);
            if (count <= 1)
            {
                solelyOwned.Add(item);
            }
            else
            {
                shared.Add(item);
            }
        }

        var relations = await _relations.GetSpaceRelationsAsync(spaceId, ct);

        return new SpaceDeletePreview(
            space.Id,
            space.Name,
            space.ParentSpaceId,
            children,
            solelyOwned,
            shared,
            relations);
    }

    public async Task DeleteSpaceWithPlanAsync(SpaceDeletePlan plan, CancellationToken ct = default)
    {
        var allSpaces = await _spaces.ListAllAsync(ct);
        var byId = allSpaces.ToDictionary(s => s.Id);
        if (!byId.TryGetValue(plan.SpaceId, out var targetSpace))
        {
            throw new EntityNotFoundException($"Space '{plan.SpaceId}' was not found.");
        }

        ValidateTargetSpace(plan.SpaceId, plan.TargetSpaceIdForChildren, byId);
        if (plan.OrphanItemsAction == OrphanItemAction.MoveToTargetSpace)
        {
            ValidateNonDeletedTarget(plan.SpaceId, plan.TargetSpaceIdForOrphanItems, byId, "orphan items");
        }

        if (plan.SharedItemsAction == SharedItemAction.ReassignToTargetSpace)
        {
            ValidateNonDeletedTarget(plan.SpaceId, plan.TargetSpaceIdForSharedItems, byId, "shared items");
        }

        await _unitOfWork.ExecuteInTransactionAsync(async token =>
        {
            var children = await _spaces.GetChildrenAsync(plan.SpaceId, token);
            foreach (var child in children)
            {
                child.AssignParent(plan.TargetSpaceIdForChildren);
                _spaces.Update(child);
            }

            var memberships = await _spaces.GetMembershipsBySpaceIdAsync(plan.SpaceId, token);
            var counts = await _spaces.GetMembershipCountsForItemsAsync(memberships.Select(m => m.ItemId), token);

            foreach (var membership in memberships)
            {
                var isSolelyOwned = counts.GetValueOrDefault(membership.ItemId, 1) <= 1;
                if (isSolelyOwned)
                {
                    await HandleOrphanMembershipAsync(membership, plan, token);
                }
                else
                {
                    await HandleSharedMembershipAsync(membership, plan, token);
                }
            }

            var relations = await _relations.GetSpaceRelationsAsync(plan.SpaceId, token);
            foreach (var relation in relations)
            {
                _relations.RemoveSpaceRelation(relation);
            }

            targetSpace.MarkDeleted();
            _spaces.Update(targetSpace);

            await _logs.AddAsync(
                new ActivityLog(
                    AuditActionType.SpaceDeletedWithInheritance,
                    nameof(Space),
                    targetSpace.Id,
                    $"Soft-deleted space '{targetSpace.Name}' with {children.Count} child space(s) inherited."),
                token);

            await _unitOfWork.SaveChangesAsync(token);
        }, ct);
    }

    public async Task RestoreSpaceAsync(Guid spaceId, CancellationToken ct = default)
    {
        var space = await _spaces.GetByIdIncludingDeletedAsync(spaceId, ct)
            ?? throw new EntityNotFoundException($"Space '{spaceId}' was not found.");

        if (space.ParentSpaceId.HasValue)
        {
            var parent = await _spaces.GetByIdAsync(space.ParentSpaceId.Value, ct);
            if (parent is null)
            {
                space.AssignParent(null);
            }
        }

        space.Restore();
        _spaces.Update(space);
        await _logs.AddAsync(new ActivityLog(AuditActionType.Restored, nameof(Space), space.Id, $"Restored space '{space.Name}'."), ct);
        await _unitOfWork.SaveChangesAsync(ct);
    }

    public async Task AddSemanticRelationAsync(
        Guid sourceSpaceId,
        Guid targetSpaceId,
        string label,
        CancellationToken ct = default)
    {
        _ = await RequireSpaceAsync(sourceSpaceId, ct);
        _ = await RequireSpaceAsync(targetSpaceId, ct);

        var existing = await _relations.FindSpaceRelationAsync(sourceSpaceId, targetSpaceId, label, ct);
        if (existing is not null)
        {
            throw new DuplicateRelationException("This semantic space relation already exists.");
        }

        var relation = new SpaceRelation(sourceSpaceId, targetSpaceId, label);
        await _relations.AddSpaceRelationAsync(relation, ct);
        await _unitOfWork.SaveChangesAsync(ct);
    }

    private async Task HandleOrphanMembershipAsync(SpaceItem membership, SpaceDeletePlan plan, CancellationToken ct)
    {
        _spaces.RemoveMembership(membership);

        switch (plan.OrphanItemsAction)
        {
            case OrphanItemAction.KeepUnassigned:
                break;

            case OrphanItemAction.MoveToTargetSpace:
                await EnsureMembershipAsync(plan.TargetSpaceIdForOrphanItems!.Value, membership.ItemId, membership.IsPinned, ct);
                break;

            case OrphanItemAction.MoveToTrash:
                var item = await _items.GetByIdAsync(membership.ItemId, ct);
                if (item is not null)
                {
                    item.MarkDeleted();
                    _items.Update(item);
                }

                break;
        }
    }

    private async Task HandleSharedMembershipAsync(SpaceItem membership, SpaceDeletePlan plan, CancellationToken ct)
    {
        _spaces.RemoveMembership(membership);

        if (plan.SharedItemsAction == SharedItemAction.ReassignToTargetSpace &&
            plan.TargetSpaceIdForSharedItems.HasValue)
        {
            await EnsureMembershipAsync(plan.TargetSpaceIdForSharedItems.Value, membership.ItemId, membership.IsPinned, ct);
        }
    }

    private async Task EnsureMembershipAsync(Guid targetSpaceId, Guid itemId, bool isPinned, CancellationToken ct)
    {
        var existing = await _spaces.FindMembershipAsync(targetSpaceId, itemId, ct);
        if (existing is null)
        {
            await _spaces.AddMembershipAsync(new SpaceItem(targetSpaceId, itemId, isPinned), ct);
        }
    }

    private async Task<Space> RequireSpaceAsync(Guid spaceId, CancellationToken ct)
        => await _spaces.GetByIdAsync(spaceId, ct)
           ?? throw new EntityNotFoundException($"Space '{spaceId}' was not found.");

    private static void EnsureNoCycle(Guid movingSpaceId, Guid proposedParentId, IReadOnlyDictionary<Guid, Space> byId)
    {
        var visited = new HashSet<Guid> { movingSpaceId };
        Guid? cursor = proposedParentId;

        while (cursor.HasValue)
        {
            if (!visited.Add(cursor.Value))
            {
                throw new CycleDetectedException("Moving the space here would create a parent-child cycle.");
            }

            cursor = byId.TryGetValue(cursor.Value, out var parent) ? parent.ParentSpaceId : null;
        }
    }

    private static void ValidateTargetSpace(Guid deletingSpaceId, Guid? targetId, IReadOnlyDictionary<Guid, Space> byId)
    {
        if (!targetId.HasValue)
        {
            return;
        }

        if (targetId.Value == deletingSpaceId || !byId.ContainsKey(targetId.Value))
        {
            throw new ValidationException("Target space for child inheritance is invalid.");
        }

        EnsureNoCycle(deletingSpaceId, targetId.Value, byId);
    }

    private static void ValidateNonDeletedTarget(
        Guid deletingSpaceId,
        Guid? targetId,
        IReadOnlyDictionary<Guid, Space> byId,
        string groupName)
    {
        if (!targetId.HasValue || targetId.Value == deletingSpaceId || !byId.ContainsKey(targetId.Value))
        {
            throw new ValidationException($"A valid target space must be selected for {groupName}.");
        }
    }
}
