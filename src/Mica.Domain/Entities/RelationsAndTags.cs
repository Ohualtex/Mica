using Mica.Domain.Enums;
using Mica.Domain.Exceptions;

namespace Mica.Domain.Entities;

/// <summary>
/// Join entity representing many-to-many membership of a workspace item inside spaces.
/// </summary>
public class SpaceItem
{
    protected SpaceItem()
    {
    }

    public SpaceItem(Guid spaceId, Guid itemId, bool isPinned = false)
    {
        SpaceId = spaceId;
        ItemId = itemId;
        IsPinned = isPinned;
        JoinedAtUtc = DateTime.UtcNow;
    }

    public Guid SpaceId { get; private set; }

    public Space? Space { get; private set; }

    public Guid ItemId { get; private set; }

    public WorkspaceItem? Item { get; private set; }

    public bool IsPinned { get; private set; }

    public DateTime JoinedAtUtc { get; private set; }

    public void SetPinned(bool pinned) => IsPinned = pinned;
}

/// <summary>
/// Reusable keyword tag attachable to workspace items.
/// </summary>
public class Tag : BaseEntity
{
    protected Tag()
    {
        Name = string.Empty;
    }

    public Tag(string name, string? colorHex = null)
    {
        Name = RequireNonEmpty(name, nameof(Name), 64);
        ColorHex = NormalizeOptional(colorHex, 16);
    }

    public string Name { get; private set; }

    public string? ColorHex { get; private set; }

    public ICollection<ItemTag> ItemTags { get; private set; } = new List<ItemTag>();

    public void Rename(string newName)
    {
        Name = RequireNonEmpty(newName, nameof(Name), 64);
        Touch();
    }

    public void UpdateColor(string? colorHex)
    {
        ColorHex = NormalizeOptional(colorHex, 16);
        Touch();
    }
}

/// <summary>
/// Join entity associating a workspace item with a tag.
/// </summary>
public class ItemTag
{
    protected ItemTag()
    {
    }

    public ItemTag(Guid itemId, Guid tagId)
    {
        ItemId = itemId;
        TagId = tagId;
    }

    public Guid ItemId { get; private set; }

    public WorkspaceItem? Item { get; private set; }

    public Guid TagId { get; private set; }

    public Tag? Tag { get; private set; }
}

/// <summary>
/// Directed semantic relation between two workspace items.
/// </summary>
public class ItemRelation : BaseEntity
{
    protected ItemRelation()
    {
        RelationLabel = string.Empty;
    }

    public ItemRelation(Guid sourceItemId, Guid targetItemId, string relationLabel)
    {
        if (sourceItemId == targetItemId)
        {
            throw new ValidationException("An item cannot have a semantic relation to itself.");
        }

        SourceItemId = sourceItemId;
        TargetItemId = targetItemId;
        RelationLabel = RequireNonEmpty(relationLabel, nameof(RelationLabel), 64);
    }

    public Guid SourceItemId { get; private set; }

    public WorkspaceItem? SourceItem { get; private set; }

    public Guid TargetItemId { get; private set; }

    public WorkspaceItem? TargetItem { get; private set; }

    public string RelationLabel { get; private set; }

    public void UpdateLabel(string relationLabel)
    {
        RelationLabel = RequireNonEmpty(relationLabel, nameof(RelationLabel), 64);
        Touch();
    }
}

/// <summary>
/// Directed semantic relation between two spaces independent of parent-child nesting.
/// </summary>
public class SpaceRelation : BaseEntity
{
    protected SpaceRelation()
    {
        RelationLabel = string.Empty;
    }

    public SpaceRelation(Guid sourceSpaceId, Guid targetSpaceId, string relationLabel)
    {
        if (sourceSpaceId == targetSpaceId)
        {
            throw new ValidationException("A space cannot have a semantic relation to itself.");
        }

        SourceSpaceId = sourceSpaceId;
        TargetSpaceId = targetSpaceId;
        RelationLabel = RequireNonEmpty(relationLabel, nameof(RelationLabel), 64);
    }

    public Guid SourceSpaceId { get; private set; }

    public Space? SourceSpace { get; private set; }

    public Guid TargetSpaceId { get; private set; }

    public Space? TargetSpace { get; private set; }

    public string RelationLabel { get; private set; }

    public void UpdateLabel(string relationLabel)
    {
        RelationLabel = RequireNonEmpty(relationLabel, nameof(RelationLabel), 64);
        Touch();
    }
}

/// <summary>
/// Immutable audit entry recording significant workspace operations.
/// </summary>
public class ActivityLog
{
    protected ActivityLog()
    {
        TargetEntityType = string.Empty;
        Summary = string.Empty;
    }

    public ActivityLog(
        AuditActionType actionType,
        string targetEntityType,
        Guid targetEntityId,
        string summary)
    {
        Id = Guid.NewGuid();
        ActionType = actionType;
        TargetEntityType = string.IsNullOrWhiteSpace(targetEntityType)
            ? throw new ValidationException("Target entity type cannot be empty.")
            : targetEntityType.Trim();
        TargetEntityId = targetEntityId;
        Summary = string.IsNullOrWhiteSpace(summary)
            ? throw new ValidationException("Activity summary cannot be empty.")
            : summary.Trim();
        CreatedAtUtc = DateTime.UtcNow;
    }

    public Guid Id { get; private set; }

    public AuditActionType ActionType { get; private set; }

    public string TargetEntityType { get; private set; }

    public Guid TargetEntityId { get; private set; }

    public string Summary { get; private set; }

    public DateTime CreatedAtUtc { get; private set; }
}
