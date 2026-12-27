using Microsoft.EntityFrameworkCore;
using Mica.Domain.Contracts;
using Mica.Domain.Entities;
using Mica.Domain.Enums;

namespace Mica.Data.Repositories;

/// <summary>
/// Generic Entity Framework Core repository implementation for <see cref="BaseEntity"/> aggregates.
/// </summary>
public class EfRepository<T> : IRepository<T> where T : BaseEntity
{
    protected readonly MicaDbContext Context;
    protected readonly DbSet<T> Set;

    public EfRepository(MicaDbContext context)
    {
        Context = context;
        Set = context.Set<T>();
    }

    public virtual async Task<T?> GetByIdAsync(Guid id, CancellationToken ct = default)
        => await Set.FirstOrDefaultAsync(e => e.Id == id, ct);

    public virtual async Task<T?> GetByIdIncludingDeletedAsync(Guid id, CancellationToken ct = default)
        => await Set.IgnoreQueryFilters().FirstOrDefaultAsync(e => e.Id == id, ct);

    public virtual async Task<IReadOnlyList<T>> ListAllAsync(CancellationToken ct = default)
        => await Set.ToListAsync(ct);

    public virtual async Task<IReadOnlyList<T>> ListDeletedAsync(CancellationToken ct = default)
        => await Set.IgnoreQueryFilters().Where(e => e.IsDeleted).ToListAsync(ct);

    public virtual async Task AddAsync(T entity, CancellationToken ct = default)
        => await Set.AddAsync(entity, ct);

    public virtual void Update(T entity)
        => Set.Update(entity);

    public virtual void RemovePermanently(T entity)
        => Set.Remove(entity);
}

public sealed class EfSpaceRepository : EfRepository<Space>, ISpaceRepository
{
    public EfSpaceRepository(MicaDbContext context) : base(context)
    {
    }

    public async Task<IReadOnlyList<Space>> GetChildrenAsync(Guid? parentSpaceId, CancellationToken ct = default)
        => await Set.Where(s => s.ParentSpaceId == parentSpaceId)
            .OrderBy(s => s.Name)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<SpaceItem>> GetMembershipsBySpaceIdAsync(Guid spaceId, CancellationToken ct = default)
        => await Context.SpaceItems
            .Where(si => si.SpaceId == spaceId)
            .ToListAsync(ct);

    public async Task<IReadOnlyDictionary<Guid, int>> GetMembershipCountsForItemsAsync(
        IEnumerable<Guid> itemIds,
        CancellationToken ct = default)
    {
        var ids = itemIds.Distinct().ToList();
        if (ids.Count == 0)
        {
            return new Dictionary<Guid, int>();
        }

        return await Context.SpaceItems
            .Where(si => ids.Contains(si.ItemId))
            .GroupBy(si => si.ItemId)
            .Select(g => new { ItemId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.ItemId, x => x.Count, ct);
    }

    public async Task AddMembershipAsync(SpaceItem membership, CancellationToken ct = default)
        => await Context.SpaceItems.AddAsync(membership, ct);

    public void RemoveMembership(SpaceItem membership)
        => Context.SpaceItems.Remove(membership);

    public async Task<SpaceItem?> FindMembershipAsync(Guid spaceId, Guid itemId, CancellationToken ct = default)
        => await Context.SpaceItems.FirstOrDefaultAsync(si => si.SpaceId == spaceId && si.ItemId == itemId, ct);
}

public sealed class EfWorkspaceItemRepository : EfRepository<WorkspaceItem>, IWorkspaceItemRepository
{
    public EfWorkspaceItemRepository(MicaDbContext context) : base(context)
    {
    }

    public async Task<WorkspaceItem?> GetDetailedByIdAsync(Guid id, CancellationToken ct = default)
        => await Set
            .Include(i => i.SpaceItems).ThenInclude(si => si.Space)
            .Include(i => i.FileLinks)
            .Include(i => i.ItemTags).ThenInclude(it => it.Tag)
            .Include(i => i.OutgoingRelations).ThenInclude(r => r.TargetItem)
            .Include(i => i.IncomingRelations).ThenInclude(r => r.SourceItem)
            .FirstOrDefaultAsync(i => i.Id == id, ct);

    public async Task<IReadOnlyList<WorkspaceItem>> ListDetailedAllAsync(CancellationToken ct = default)
        => await Set
            .Include(i => i.SpaceItems).ThenInclude(si => si.Space)
            .Include(i => i.FileLinks)
            .Include(i => i.ItemTags).ThenInclude(it => it.Tag)
            .Include(i => i.OutgoingRelations).ThenInclude(r => r.TargetItem)
            .OrderByDescending(i => i.UpdatedAtUtc)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<WorkspaceItem>> GetBySpaceIdAsync(Guid spaceId, CancellationToken ct = default)
        => await Set
            .Where(i => i.SpaceItems.Any(si => si.SpaceId == spaceId))
            .OrderByDescending(i => i.UpdatedAtUtc)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<WorkspaceItem>> GetUnassignedAsync(CancellationToken ct = default)
        => await Set
            .Where(i => !i.SpaceItems.Any())
            .OrderByDescending(i => i.UpdatedAtUtc)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<WorkspaceItem>> SearchAsync(string query, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return await Set.OrderByDescending(i => i.UpdatedAtUtc).ToListAsync(ct);
        }

        var pattern = $"%{query.Trim()}%";
        return await Set
            .Where(i => EF.Functions.Like(i.Title, pattern) || EF.Functions.Like(i.ContentMarkdown, pattern))
            .OrderByDescending(i => i.UpdatedAtUtc)
            .ToListAsync(ct);
    }
}

public sealed class EfFileLinkRepository : EfRepository<FileLink>, IFileLinkRepository
{
    public EfFileLinkRepository(MicaDbContext context) : base(context)
    {
    }

    public async Task<IReadOnlyList<FileLink>> GetByItemIdAsync(Guid workspaceItemId, CancellationToken ct = default)
        => await Set.Where(f => f.WorkspaceItemId == workspaceItemId).ToListAsync(ct);

    public async Task<IReadOnlyList<FileLink>> GetDetachedLinksAsync(CancellationToken ct = default)
        => await Set.Where(f => f.Status == FileLinkStatus.Detached).ToListAsync(ct);
}

public sealed class EfTagRepository : EfRepository<Tag>, ITagRepository
{
    public EfTagRepository(MicaDbContext context) : base(context)
    {
    }

    public async Task<Tag?> FindByNameAsync(string name, CancellationToken ct = default)
    {
        var normalized = name.Trim().ToLowerInvariant();
        return await Set.FirstOrDefaultAsync(t => t.Name.ToLower() == normalized, ct);
    }

    public async Task<ItemTag?> FindItemTagAsync(Guid itemId, Guid tagId, CancellationToken ct = default)
        => await Context.ItemTags.FirstOrDefaultAsync(it => it.ItemId == itemId && it.TagId == tagId, ct);

    public async Task AddItemTagAsync(ItemTag itemTag, CancellationToken ct = default)
        => await Context.ItemTags.AddAsync(itemTag, ct);

    public void RemoveItemTag(ItemTag itemTag)
        => Context.ItemTags.Remove(itemTag);
}

public sealed class EfRelationRepository : IRelationRepository
{
    private readonly MicaDbContext _context;

    public EfRelationRepository(MicaDbContext context)
    {
        _context = context;
    }

    public async Task<IReadOnlyList<ItemRelation>> GetItemRelationsAsync(Guid itemId, CancellationToken ct = default)
        => await _context.ItemRelations
            .Where(r => r.SourceItemId == itemId || r.TargetItemId == itemId)
            .ToListAsync(ct);

    public async Task<ItemRelation?> FindItemRelationAsync(Guid sourceId, Guid targetId, string label, CancellationToken ct = default)
    {
        var normalized = label.Trim().ToLowerInvariant();
        return await _context.ItemRelations.FirstOrDefaultAsync(
            r => r.SourceItemId == sourceId && r.TargetItemId == targetId && r.RelationLabel.ToLower() == normalized,
            ct);
    }

    public async Task AddItemRelationAsync(ItemRelation relation, CancellationToken ct = default)
        => await _context.ItemRelations.AddAsync(relation, ct);

    public void RemoveItemRelation(ItemRelation relation)
        => _context.ItemRelations.Remove(relation);

    public async Task<IReadOnlyList<SpaceRelation>> GetSpaceRelationsAsync(Guid spaceId, CancellationToken ct = default)
        => await _context.SpaceRelations
            .Where(r => r.SourceSpaceId == spaceId || r.TargetSpaceId == spaceId)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<SpaceRelation>> ListAllSpaceRelationsAsync(CancellationToken ct = default)
        => await _context.SpaceRelations.ToListAsync(ct);

    public async Task<SpaceRelation?> FindSpaceRelationAsync(Guid sourceId, Guid targetId, string label, CancellationToken ct = default)
    {
        var normalized = label.Trim().ToLowerInvariant();
        return await _context.SpaceRelations.FirstOrDefaultAsync(
            r => r.SourceSpaceId == sourceId && r.TargetSpaceId == targetId && r.RelationLabel.ToLower() == normalized,
            ct);
    }

    public async Task AddSpaceRelationAsync(SpaceRelation relation, CancellationToken ct = default)
        => await _context.SpaceRelations.AddAsync(relation, ct);

    public void RemoveSpaceRelation(SpaceRelation relation)
        => _context.SpaceRelations.Remove(relation);
}

public sealed class EfActivityLogRepository : IActivityLogRepository
{
    private readonly MicaDbContext _context;

    public EfActivityLogRepository(MicaDbContext context)
    {
        _context = context;
    }

    public async Task AddAsync(ActivityLog entry, CancellationToken ct = default)
        => await _context.ActivityLogs.AddAsync(entry, ct);

    public async Task<IReadOnlyList<ActivityLog>> GetRecentAsync(int count = 50, CancellationToken ct = default)
        => await _context.ActivityLogs
            .OrderByDescending(l => l.CreatedAtUtc)
            .Take(count)
            .ToListAsync(ct);
}

/// <summary>
/// Unit of Work coordinating EF Core persistence and SQLite database transactions.
/// </summary>
public sealed class EfUnitOfWork : IUnitOfWork
{
    private readonly MicaDbContext _context;

    public EfUnitOfWork(MicaDbContext context)
    {
        _context = context;
    }

    public Task<int> SaveChangesAsync(CancellationToken ct = default)
        => _context.SaveChangesAsync(ct);

    public async Task ExecuteInTransactionAsync(Func<CancellationToken, Task> operation, CancellationToken ct = default)
    {
        await using var transaction = await _context.Database.BeginTransactionAsync(ct);
        try
        {
            await operation(ct);
            await transaction.CommitAsync(ct);
        }
        catch
        {
            await transaction.RollbackAsync(ct);
            throw;
        }
    }
}

/// <summary>
/// Helper to configure SQLite options and ensure schema creation on startup.
/// </summary>
public static class MicaDatabaseBootstrapper
{
    public static DbContextOptions<MicaDbContext> CreateSqliteOptions(string databaseFilePath)
    {
        var directory = Path.GetDirectoryName(databaseFilePath);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        return new DbContextOptionsBuilder<MicaDbContext>()
            .UseSqlite($"Data Source={databaseFilePath}")
            .Options;
    }

    public static async Task EnsureCreatedAsync(MicaDbContext context, CancellationToken ct = default)
    {
        await context.Database.EnsureCreatedAsync(ct);
    }
}
