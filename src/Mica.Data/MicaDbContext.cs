using Microsoft.EntityFrameworkCore;
using Mica.Domain.Entities;

namespace Mica.Data;

/// <summary>
/// Entity Framework Core database context backing Mica's relational SQLite store.
/// </summary>
public sealed class MicaDbContext : DbContext
{
    public MicaDbContext(DbContextOptions<MicaDbContext> options) : base(options)
    {
    }

    public DbSet<Space> Spaces => Set<Space>();
    public DbSet<WorkspaceItem> WorkspaceItems => Set<WorkspaceItem>();
    public DbSet<SpaceItem> SpaceItems => Set<SpaceItem>();
    public DbSet<FileLink> FileLinks => Set<FileLink>();
    public DbSet<Tag> Tags => Set<Tag>();
    public DbSet<ItemTag> ItemTags => Set<ItemTag>();
    public DbSet<ItemRelation> ItemRelations => Set<ItemRelation>();
    public DbSet<SpaceRelation> SpaceRelations => Set<SpaceRelation>();
    public DbSet<ActivityLog> ActivityLogs => Set<ActivityLog>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        ConfigureSpaces(modelBuilder);
        ConfigureWorkspaceItems(modelBuilder);
        ConfigureSpaceItems(modelBuilder);
        ConfigureFileLinks(modelBuilder);
        ConfigureTags(modelBuilder);
        ConfigureRelations(modelBuilder);
        ConfigureActivityLogs(modelBuilder);
    }

    private static void ConfigureSpaces(ModelBuilder modelBuilder)
    {
        var entity = modelBuilder.Entity<Space>();
        entity.ToTable("Spaces");
        entity.HasKey(s => s.Id);
        entity.Property(s => s.Name).IsRequired().HasMaxLength(120);
        entity.Property(s => s.Description).HasMaxLength(1000);
        entity.Property(s => s.ColorHex).HasMaxLength(16);
        entity.Property(s => s.IconKey).HasMaxLength(64);
        entity.HasQueryFilter(s => !s.IsDeleted);

        entity.HasOne(s => s.ParentSpace)
            .WithMany(s => s.Children)
            .HasForeignKey(s => s.ParentSpaceId)
            .OnDelete(DeleteBehavior.Restrict);
    }

    private static void ConfigureWorkspaceItems(ModelBuilder modelBuilder)
    {
        var entity = modelBuilder.Entity<WorkspaceItem>();
        entity.ToTable("WorkspaceItems");
        entity.HasKey(i => i.Id);
        entity.Property(i => i.Title).IsRequired().HasMaxLength(200);
        entity.Property(i => i.ContentMarkdown).IsRequired();
        entity.HasQueryFilter(i => !i.IsDeleted);
    }

    private static void ConfigureSpaceItems(ModelBuilder modelBuilder)
    {
        var entity = modelBuilder.Entity<SpaceItem>();
        entity.ToTable("SpaceItems");
        entity.HasKey(si => new { si.SpaceId, si.ItemId });
        entity.HasQueryFilter(si => !si.Space!.IsDeleted && !si.Item!.IsDeleted);

        entity.HasOne(si => si.Space)
            .WithMany(s => s.SpaceItems)
            .HasForeignKey(si => si.SpaceId)
            .OnDelete(DeleteBehavior.Cascade);

        entity.HasOne(si => si.Item)
            .WithMany(i => i.SpaceItems)
            .HasForeignKey(si => si.ItemId)
            .OnDelete(DeleteBehavior.Cascade);
    }

    private static void ConfigureFileLinks(ModelBuilder modelBuilder)
    {
        var entity = modelBuilder.Entity<FileLink>();
        entity.ToTable("FileLinks");
        entity.HasKey(fl => fl.Id);
        entity.Property(fl => fl.OriginalPath).IsRequired().HasMaxLength(1024);
        entity.Property(fl => fl.DisplayName).IsRequired().HasMaxLength(260);
        entity.HasQueryFilter(fl => !fl.IsDeleted && !fl.WorkspaceItem!.IsDeleted);

        entity.HasOne(fl => fl.WorkspaceItem)
            .WithMany(i => i.FileLinks)
            .HasForeignKey(fl => fl.WorkspaceItemId)
            .OnDelete(DeleteBehavior.Cascade);
    }

    private static void ConfigureTags(ModelBuilder modelBuilder)
    {
        var tag = modelBuilder.Entity<Tag>();
        tag.ToTable("Tags");
        tag.HasKey(t => t.Id);
        tag.Property(t => t.Name).IsRequired().HasMaxLength(64);
        tag.Property(t => t.ColorHex).HasMaxLength(16);
        tag.HasIndex(t => t.Name).IsUnique();
        tag.HasQueryFilter(t => !t.IsDeleted);

        var itemTag = modelBuilder.Entity<ItemTag>();
        itemTag.ToTable("ItemTags");
        itemTag.HasKey(it => new { it.ItemId, it.TagId });
        itemTag.HasQueryFilter(it => !it.Item!.IsDeleted && !it.Tag!.IsDeleted);

        itemTag.HasOne(it => it.Item)
            .WithMany(i => i.ItemTags)
            .HasForeignKey(it => it.ItemId)
            .OnDelete(DeleteBehavior.Cascade);

        itemTag.HasOne(it => it.Tag)
            .WithMany(t => t.ItemTags)
            .HasForeignKey(it => it.TagId)
            .OnDelete(DeleteBehavior.Cascade);
    }

    private static void ConfigureRelations(ModelBuilder modelBuilder)
    {
        var itemRelation = modelBuilder.Entity<ItemRelation>();
        itemRelation.ToTable("ItemRelations");
        itemRelation.HasKey(r => r.Id);
        itemRelation.Property(r => r.RelationLabel).IsRequired().HasMaxLength(64);
        itemRelation.HasQueryFilter(r => !r.IsDeleted && !r.SourceItem!.IsDeleted && !r.TargetItem!.IsDeleted);

        itemRelation.HasOne(r => r.SourceItem)
            .WithMany(i => i.OutgoingRelations)
            .HasForeignKey(r => r.SourceItemId)
            .OnDelete(DeleteBehavior.Restrict);

        itemRelation.HasOne(r => r.TargetItem)
            .WithMany(i => i.IncomingRelations)
            .HasForeignKey(r => r.TargetItemId)
            .OnDelete(DeleteBehavior.Restrict);

        var spaceRelation = modelBuilder.Entity<SpaceRelation>();
        spaceRelation.ToTable("SpaceRelations");
        spaceRelation.HasKey(r => r.Id);
        spaceRelation.Property(r => r.RelationLabel).IsRequired().HasMaxLength(64);
        spaceRelation.HasQueryFilter(r => !r.IsDeleted && !r.SourceSpace!.IsDeleted && !r.TargetSpace!.IsDeleted);

        spaceRelation.HasOne(r => r.SourceSpace)
            .WithMany(s => s.OutgoingRelations)
            .HasForeignKey(r => r.SourceSpaceId)
            .OnDelete(DeleteBehavior.Restrict);

        spaceRelation.HasOne(r => r.TargetSpace)
            .WithMany(s => s.IncomingRelations)
            .HasForeignKey(r => r.TargetSpaceId)
            .OnDelete(DeleteBehavior.Restrict);
    }

    private static void ConfigureActivityLogs(ModelBuilder modelBuilder)
    {
        var log = modelBuilder.Entity<ActivityLog>();
        log.ToTable("ActivityLogs");
        log.HasKey(l => l.Id);
        log.Property(l => l.TargetEntityType).IsRequired().HasMaxLength(64);
        log.Property(l => l.Summary).IsRequired().HasMaxLength(500);
    }
}
