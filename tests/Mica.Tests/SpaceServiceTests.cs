using Mica.Domain.Contracts;
using Mica.Domain.Enums;
using Mica.Domain.Exceptions;

namespace Mica.Tests;

public sealed class SpaceServiceTests
{
    [Fact]
    public async Task MoveSpace_ToDescendant_ThrowsCycleDetectedException()
    {
        using var ctx = new TestWorkspaceContext();
        var root = await ctx.SpaceService.CreateSpaceAsync("Root");
        var child = await ctx.SpaceService.CreateSpaceAsync("Child", root.Id);
        var grandChild = await ctx.SpaceService.CreateSpaceAsync("GrandChild", child.Id);

        await Assert.ThrowsAsync<CycleDetectedException>(() =>
            ctx.SpaceService.MoveSpaceAsync(root.Id, grandChild.Id));
    }

    [Fact]
    public async Task BuildSpaceTree_ReturnsNestedHierarchy()
    {
        using var ctx = new TestWorkspaceContext();
        var work = await ctx.SpaceService.CreateSpaceAsync("Work");
        var dev = await ctx.SpaceService.CreateSpaceAsync("Dev", work.Id);
        _ = await ctx.SpaceService.CreateSpaceAsync("Personal");

        var tree = await ctx.SpaceService.BuildSpaceTreeAsync();

        Assert.Equal(2, tree.Count);
        var workNode = Assert.Single(tree, n => n.Space.Id == work.Id);
        Assert.Single(workNode.Children, c => c.Space.Id == dev.Id);
    }

    [Fact]
    public async Task DeleteSpaceWithPlan_PreservesChildrenAndSharedMembershipsWithoutDuplication()
    {
        using var ctx = new TestWorkspaceContext();
        var grandParent = await ctx.SpaceService.CreateSpaceAsync("University");
        var parentToDelete = await ctx.SpaceService.CreateSpaceAsync("OOP Course", grandParent.Id);
        var childSpace = await ctx.SpaceService.CreateSpaceAsync("Assignments", parentToDelete.Id);
        var otherSpace = await ctx.SpaceService.CreateSpaceAsync("Archive");

        var orphanItem = await ctx.ItemService.CreateItemAsync("Course Syllabus", "Intro", parentToDelete.Id);
        var sharedItem = await ctx.ItemService.CreateItemAsync("Shared Reference", "Notes", parentToDelete.Id);
        await ctx.ItemService.AssignToSpaceAsync(sharedItem.Id, otherSpace.Id);

        await ctx.SpaceService.AddSemanticRelationAsync(parentToDelete.Id, otherSpace.Id, "related");

        var preview = await ctx.SpaceService.BuildDeletePreviewAsync(parentToDelete.Id);
        Assert.Single(preview.DirectChildSpaces);
        Assert.Single(preview.SolelyOwnedItems);
        Assert.Single(preview.SharedItems);
        Assert.Single(preview.SemanticRelations);
        Assert.Equal(grandParent.Id, preview.DefaultTargetParentId);

        var plan = new SpaceDeletePlan(
            parentToDelete.Id,
            TargetSpaceIdForChildren: preview.DefaultTargetParentId,
            OrphanItemsAction: OrphanItemAction.KeepUnassigned,
            TargetSpaceIdForOrphanItems: null,
            SharedItemsAction: SharedItemAction.UnlinkFromDeletedSpace,
            TargetSpaceIdForSharedItems: null);

        await ctx.SpaceService.DeleteSpaceWithPlanAsync(plan);

        var deletedSpace = await ctx.Spaces.GetByIdAsync(parentToDelete.Id);
        Assert.Null(deletedSpace);

        var inheritedChild = await ctx.Spaces.GetByIdAsync(childSpace.Id);
        Assert.NotNull(inheritedChild);
        Assert.Equal(grandParent.Id, inheritedChild.ParentSpaceId);

        var unassigned = await ctx.Items.GetUnassignedAsync();
        Assert.Contains(unassigned, i => i.Id == orphanItem.Id);

        var otherSpaceItems = await ctx.Items.GetBySpaceIdAsync(otherSpace.Id);
        var sharedFetched = Assert.Single(otherSpaceItems, i => i.Id == sharedItem.Id);
        Assert.Equal("Shared Reference", sharedFetched.Title);

        await ctx.SpaceService.RestoreSpaceAsync(parentToDelete.Id);
        var restored = await ctx.Spaces.GetByIdAsync(parentToDelete.Id);
        Assert.NotNull(restored);
    }
}
