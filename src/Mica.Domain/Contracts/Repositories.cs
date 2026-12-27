using Mica.Domain.Entities;

namespace Mica.Domain.Contracts;

/// <summary>
/// Generic repository contract for aggregate entities inheriting from <see cref="BaseEntity"/>.
/// </summary>
public interface IRepository<T> where T : BaseEntity
{
    Task<T?> GetByIdAsync(Guid id, CancellationToken ct = default);

    Task<T?> GetByIdIncludingDeletedAsync(Guid id, CancellationToken ct = default);

    Task<IReadOnlyList<T>> ListAllAsync(CancellationToken ct = default);

    Task<IReadOnlyList<T>> ListDeletedAsync(CancellationToken ct = default);

    Task AddAsync(T entity, CancellationToken ct = default);

    void Update(T entity);

    void RemovePermanently(T entity);
}

/// <summary>
/// Specialized repository for hierarchical space navigation, memberships, and safe deletion previews.
/// </summary>
public interface ISpaceRepository : IRepository<Space>
{
    Task<IReadOnlyList<Space>> GetChildrenAsync(Guid? parentSpaceId, CancellationToken ct = default);

    Task<IReadOnlyList<SpaceItem>> GetMembershipsBySpaceIdAsync(Guid spaceId, CancellationToken ct = default);

    Task<IReadOnlyDictionary<Guid, int>> GetMembershipCountsForItemsAsync(
        IEnumerable<Guid> itemIds,
        CancellationToken ct = default);

    Task AddMembershipAsync(SpaceItem membership, CancellationToken ct = default);

    void RemoveMembership(SpaceItem membership);

    Task<SpaceItem?> FindMembershipAsync(Guid spaceId, Guid itemId, CancellationToken ct = default);
}

/// <summary>
/// Specialized repository for querying workspace items, tags, and search matches.
/// </summary>
public interface IWorkspaceItemRepository : IRepository<WorkspaceItem>
{
    Task<WorkspaceItem?> GetDetailedByIdAsync(Guid id, CancellationToken ct = default);

    Task<IReadOnlyList<WorkspaceItem>> ListDetailedAllAsync(CancellationToken ct = default);

    Task<IReadOnlyList<WorkspaceItem>> GetBySpaceIdAsync(Guid spaceId, CancellationToken ct = default);

    Task<IReadOnlyList<WorkspaceItem>> GetUnassignedAsync(CancellationToken ct = default);

    Task<IReadOnlyList<WorkspaceItem>> SearchAsync(string query, CancellationToken ct = default);
}

/// <summary>
/// Specialized repository for external physical file links and detached state queries.
/// </summary>
public interface IFileLinkRepository : IRepository<FileLink>
{
    Task<IReadOnlyList<FileLink>> GetByItemIdAsync(Guid workspaceItemId, CancellationToken ct = default);

    Task<IReadOnlyList<FileLink>> GetDetachedLinksAsync(CancellationToken ct = default);
}

/// <summary>
/// Repository for tags and item-tag assignments.
/// </summary>
public interface ITagRepository : IRepository<Tag>
{
    Task<Tag?> FindByNameAsync(string name, CancellationToken ct = default);

    Task<ItemTag?> FindItemTagAsync(Guid itemId, Guid tagId, CancellationToken ct = default);

    Task AddItemTagAsync(ItemTag itemTag, CancellationToken ct = default);

    void RemoveItemTag(ItemTag itemTag);
}

/// <summary>
/// Repository for directed semantic relations between items and between spaces.
/// </summary>
public interface IRelationRepository
{
    Task<IReadOnlyList<ItemRelation>> GetItemRelationsAsync(Guid itemId, CancellationToken ct = default);

    Task<ItemRelation?> FindItemRelationAsync(Guid sourceId, Guid targetId, string label, CancellationToken ct = default);

    Task AddItemRelationAsync(ItemRelation relation, CancellationToken ct = default);

    void RemoveItemRelation(ItemRelation relation);

    Task<IReadOnlyList<SpaceRelation>> GetSpaceRelationsAsync(Guid spaceId, CancellationToken ct = default);

    Task<IReadOnlyList<SpaceRelation>> ListAllSpaceRelationsAsync(CancellationToken ct = default);

    Task<SpaceRelation?> FindSpaceRelationAsync(Guid sourceId, Guid targetId, string label, CancellationToken ct = default);

    Task AddSpaceRelationAsync(SpaceRelation relation, CancellationToken ct = default);

    void RemoveSpaceRelation(SpaceRelation relation);
}

/// <summary>
/// Repository for immutable audit logs.
/// </summary>
public interface IActivityLogRepository
{
    Task AddAsync(ActivityLog entry, CancellationToken ct = default);

    Task<IReadOnlyList<ActivityLog>> GetRecentAsync(int count = 50, CancellationToken ct = default);
}

/// <summary>
/// Coordinates atomic persistence and database transactions across repositories.
/// </summary>
public interface IUnitOfWork
{
    Task<int> SaveChangesAsync(CancellationToken ct = default);

    Task ExecuteInTransactionAsync(Func<CancellationToken, Task> operation, CancellationToken ct = default);
}
