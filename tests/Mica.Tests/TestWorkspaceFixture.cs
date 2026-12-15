using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Mica.Data;
using Mica.Data.Repositories;
using Mica.Domain.Contracts;
using Mica.Services;

namespace Mica.Tests;

/// <summary>
/// Provides an isolated in-memory SQLite database with real relational constraints for each test.
/// </summary>
internal sealed class TestWorkspaceContext : IDisposable
{
    private readonly SqliteConnection _connection;

    public TestWorkspaceContext()
    {
        _connection = new SqliteConnection("DataSource=:memory:");
        _connection.Open();

        var options = new DbContextOptionsBuilder<MicaDbContext>()
            .UseSqlite(_connection)
            .Options;

        DbContext = new MicaDbContext(options);
        DbContext.Database.EnsureCreated();

        Spaces = new EfSpaceRepository(DbContext);
        Items = new EfWorkspaceItemRepository(DbContext);
        FileLinks = new EfFileLinkRepository(DbContext);
        Tags = new EfTagRepository(DbContext);
        Relations = new EfRelationRepository(DbContext);
        Logs = new EfActivityLogRepository(DbContext);
        UnitOfWork = new EfUnitOfWork(DbContext);

        SpaceService = new SpaceService(Spaces, Items, Relations, Logs, UnitOfWork);
        ItemService = new WorkspaceItemService(Items, Spaces, Tags, Relations, Logs, UnitOfWork);
    }

    public MicaDbContext DbContext { get; }
    public ISpaceRepository Spaces { get; }
    public IWorkspaceItemRepository Items { get; }
    public IFileLinkRepository FileLinks { get; }
    public ITagRepository Tags { get; }
    public IRelationRepository Relations { get; }
    public IActivityLogRepository Logs { get; }
    public IUnitOfWork UnitOfWork { get; }
    public SpaceService SpaceService { get; }
    public WorkspaceItemService ItemService { get; }

    public void Dispose()
    {
        DbContext.Dispose();
        _connection.Dispose();
    }
}
