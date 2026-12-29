using Mica.Domain.Entities;
using Mica.Domain.Enums;
using Mica.Domain.Exceptions;
using Mica.Services;
using Mica.Services.Security;

namespace Mica.Tests;

public sealed class DomainAndUnlinkCoverageTests
{
    [Fact]
    public async Task RemoveLinkAsync_DeletesOnlyDatabaseReference_AndLeavesPhysicalFileIntact()
    {
        using var ctx = new TestWorkspaceContext();
        var item = await ctx.ItemService.CreateItemAsync("Görsel Notu", "İçerik");
        var tempFile = Path.GetTempFileName();
        await File.WriteAllTextAsync(tempFile, "physical-content");

        try
        {
            var flService = new FileLinkService(ctx.FileLinks, ctx.Items, ctx.Spaces, new LocalFileSystemProbe(), ctx.Logs, ctx.UnitOfWork);
            var link = await flService.AttachPhysicalPathAsync(tempFile, item.Id);

            await flService.RemoveLinkAsync(link.Id);

            var remaining = await ctx.FileLinks.GetByItemIdAsync(item.Id);
            Assert.Empty(remaining);
            Assert.True(File.Exists(tempFile));
        }
        finally
        {
            if (File.Exists(tempFile)) File.Delete(tempFile);
        }
    }

    [Fact]
    public async Task RemoveRelationAsync_DeletesLink_AndThrowsWhenMissing()
    {
        using var ctx = new TestWorkspaceContext();
        var a = await ctx.ItemService.CreateItemAsync("Not A", "A");
        var b = await ctx.ItemService.CreateItemAsync("Not B", "B");

        await ctx.ItemService.AddRelationAsync(a.Id, b.Id, "belgeler");
        var before = await ctx.Relations.GetItemRelationsAsync(a.Id);
        Assert.Single(before);

        await ctx.ItemService.RemoveRelationAsync(a.Id, b.Id, "belgeler");
        var after = await ctx.Relations.GetItemRelationsAsync(a.Id);
        Assert.Empty(after);

        await Assert.ThrowsAsync<EntityNotFoundException>(() =>
            ctx.ItemService.RemoveRelationAsync(a.Id, b.Id, "belgeler"));
    }

    [Fact]
    public async Task SpaceService_RenameAndSemanticRelations_WorkAndRejectDuplicates()
    {
        using var ctx = new TestWorkspaceContext();
        var s1 = await ctx.SpaceService.CreateSpaceAsync("Eski Ad");
        var s2 = await ctx.SpaceService.CreateSpaceAsync("Hedef Alan");

        await ctx.SpaceService.RenameSpaceAsync(s1.Id, "Yeni Ad");
        var reloaded = await ctx.Spaces.GetByIdAsync(s1.Id);
        Assert.Equal("Yeni Ad", reloaded!.Name);

        await ctx.SpaceService.AddSemanticRelationAsync(s1.Id, s2.Id, "ilgili");
        var rels = await ctx.Relations.ListAllSpaceRelationsAsync();
        Assert.Single(rels);

        await Assert.ThrowsAsync<DuplicateRelationException>(() =>
            ctx.SpaceService.AddSemanticRelationAsync(s1.Id, s2.Id, "ilgili"));
        await Assert.ThrowsAsync<ValidationException>(() =>
            ctx.SpaceService.AddSemanticRelationAsync(s1.Id, s1.Id, "kendisi"));
    }

    [Fact]
    public async Task WorkspaceItem_UpdateContent_SpaceMembership_TagRemoval_AndSearch()
    {
        using var ctx = new TestWorkspaceContext();
        var sp = await ctx.SpaceService.CreateSpaceAsync("Dersler");
        var item = await ctx.ItemService.CreateItemAsync("İlk Başlık", "İlk metin");

        await ctx.ItemService.UpdateContentAsync(item.Id, "Güncel Başlık", "Algoritma ve Dijkstra analizi");
        await ctx.ItemService.AssignToSpaceAsync(item.Id, sp.Id);
        var tag = await ctx.ItemService.AddTagAsync(item.Id, "Algoritma");

        var found = await ctx.Items.SearchAsync("Dijkstra");
        Assert.Single(found);
        Assert.Equal("Güncel Başlık", found[0].Title);

        await ctx.ItemService.RemoveTagAsync(item.Id, tag.Id);
        await ctx.ItemService.RemoveFromSpaceAsync(item.Id, sp.Id);

        var detailed = await ctx.Items.GetDetailedByIdAsync(item.Id);
        Assert.Empty(detailed!.ItemTags);
        Assert.Empty(detailed.SpaceItems);
    }

    [Fact]
    public async Task WorkspaceItem_PermanentDelete_RemovesFromDatabase()
    {
        using var ctx = new TestWorkspaceContext();
        var item = await ctx.ItemService.CreateItemAsync("Silinecek", "Geçici");

        await ctx.ItemService.SoftDeleteItemAsync(item.Id);
        Assert.Single(await ctx.Items.ListDeletedAsync());

        await ctx.ItemService.PermanentlyDeleteItemAsync(item.Id);
        Assert.Empty(await ctx.Items.ListDeletedAsync());
        Assert.Null(await ctx.Items.GetByIdIncludingDeletedAsync(item.Id));
    }

    [Fact]
    public void DomainInvariants_EnforceValidationRules()
    {
        Assert.Throws<ValidationException>(() => new Space("   "));
        Assert.Throws<ValidationException>(() => new WorkspaceItem(""));
        Assert.Throws<ValidationException>(() => new Tag("  "));
        Assert.Throws<ValidationException>(() => new FileLink(Guid.NewGuid(), " ", false, null));

        var sp = new Space("Kök");
        Assert.Throws<CycleDetectedException>(() => sp.AssignParent(sp.Id));
    }

    [Fact]
    public async Task WindowsDpapiSecretStore_EncryptsRoundTripsAndDeletes()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var tempSecrets = Path.Combine(Path.GetTempPath(), $"mica_dpapi_test_{Guid.NewGuid():N}.dat");
        try
        {
            var store = new WindowsDpapiSecretStore(tempSecrets);
            const string secret = "AIzaSy-Mica-Test-Secret-12345";

            await store.SaveSecretAsync("gemini", secret);
            Assert.True(File.Exists(tempSecrets));

            // Encrypted file on disk must never contain plaintext API key
            var rawDiskText = await File.ReadAllTextAsync(tempSecrets);
            Assert.DoesNotContain(secret, rawDiskText);

            var loaded = await store.GetSecretAsync("gemini");
            Assert.Equal(secret, loaded);

            await store.DeleteSecretAsync("gemini");
            Assert.Null(await store.GetSecretAsync("gemini"));
        }
        finally
        {
            if (File.Exists(tempSecrets)) File.Delete(tempSecrets);
        }
    }
}
