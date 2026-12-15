using Mica.Domain.Contracts;
using Mica.Domain.Enums;
using Mica.Domain.Exceptions;
using Mica.Services;

namespace Mica.Tests;

public sealed class WorkspaceItemAndFileLinkTests
{
    private sealed class FakeFileSystemProbe : IFileSystemProbe
    {
        private readonly Dictionary<string, FileProbeResult> _entries = new(StringComparer.OrdinalIgnoreCase);

        public void SetEntry(string path, bool exists, bool isDirectory = false, long? sizeBytes = 1024)
            => _entries[path] = new FileProbeResult(exists, isDirectory, sizeBytes);

        public FileProbeResult Probe(string path)
            => _entries.TryGetValue(path, out var result)
                ? result
                : new FileProbeResult(false, false, null);
    }

    [Fact]
    public async Task CreateItemWithoutSpace_AndEvolveToTask_WorksCleanly()
    {
        using var ctx = new TestWorkspaceContext();

        var item = await ctx.ItemService.CreateItemAsync("Quick Thought", "Start without any space.");
        Assert.False(item.IsTaskEnabled);

        var unassigned = await ctx.Items.GetUnassignedAsync();
        Assert.Single(unassigned, i => i.Id == item.Id);

        var due = new DateTime(2026, 12, 25, 12, 0, 0, DateTimeKind.Utc);
        var updated = await ctx.ItemService.ConfigureTaskAsync(
            item.Id,
            isTaskEnabled: true,
            WorkTaskStatus.InProgress,
            WorkTaskPriority.High,
            due);

        Assert.True(updated.IsTaskEnabled);
        Assert.Equal(WorkTaskStatus.InProgress, updated.TaskStatus);
        Assert.Equal(WorkTaskPriority.High, updated.Priority);
        Assert.Equal(due, updated.DueDateUtc);
    }

    [Fact]
    public async Task DuplicateSpaceMembership_AndSelfRelation_AreRejected()
    {
        using var ctx = new TestWorkspaceContext();
        var space = await ctx.SpaceService.CreateSpaceAsync("Notes");
        var item = await ctx.ItemService.CreateItemAsync("Note A", "Body", space.Id);

        await Assert.ThrowsAsync<DuplicateRelationException>(() =>
            ctx.ItemService.AssignToSpaceAsync(item.Id, space.Id));

        await Assert.ThrowsAsync<ValidationException>(() =>
            ctx.ItemService.AddRelationAsync(item.Id, item.Id, "self"));
    }

    [Fact]
    public async Task FileLink_EntersDetachedWhenMissing_PreservesItem_AndRelinks()
    {
        using var ctx = new TestWorkspaceContext();
        var probe = new FakeFileSystemProbe();
        var originalPath = @"C:\Docs\DesignSpec.pdf";
        var movedPath = @"D:\Archive\DesignSpec.pdf";
        probe.SetEntry(originalPath, exists: true, sizeBytes: 4096);

        var fileService = new FileLinkService(
            ctx.FileLinks,
            ctx.Items,
            ctx.Spaces,
            probe,
            ctx.Logs,
            ctx.UnitOfWork);

        var link = await fileService.AttachPhysicalPathAsync(originalPath);
        await ctx.ItemService.UpdateContentAsync(link.WorkspaceItemId, "Design Spec", "Important notes stay intact.");

        probe.SetEntry(originalPath, exists: false);
        var detachedCount = await fileService.VerifyAllLinksAsync();
        Assert.Equal(1, detachedCount);

        var detachedLinks = await ctx.FileLinks.GetDetachedLinksAsync();
        var detached = Assert.Single(detachedLinks);
        Assert.Equal(FileLinkStatus.Detached, detached.Status);

        var preservedItem = await ctx.Items.GetByIdAsync(link.WorkspaceItemId);
        Assert.NotNull(preservedItem);
        Assert.Equal("Important notes stay intact.", preservedItem.ContentMarkdown);

        probe.SetEntry(movedPath, exists: true, sizeBytes: 4096);
        var relinked = await fileService.RelinkAsync(link.Id, movedPath);
        Assert.Equal(FileLinkStatus.Active, relinked.Status);
        Assert.Equal(movedPath, relinked.OriginalPath);
    }

    [Fact]
    public async Task SoftDeleteAndRestore_ItemLifecycleWorks()
    {
        using var ctx = new TestWorkspaceContext();
        var item = await ctx.ItemService.CreateItemAsync("Temp Idea", "Draft");

        await ctx.ItemService.SoftDeleteItemAsync(item.Id);
        Assert.Null(await ctx.Items.GetByIdAsync(item.Id));
        Assert.Single(await ctx.Items.ListDeletedAsync());

        await ctx.ItemService.RestoreItemAsync(item.Id);
        Assert.NotNull(await ctx.Items.GetByIdAsync(item.Id));
        Assert.Empty(await ctx.Items.ListDeletedAsync());
    }
}
