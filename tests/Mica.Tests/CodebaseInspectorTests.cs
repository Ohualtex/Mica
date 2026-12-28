using Mica.Services;
using Mica.Services.CodeWorkspace;

namespace Mica.Tests;

public sealed class CodebaseInspectorTests
{
    [Fact]
    public void ScanDirectoryTree_SkipsNoiseFoldersAndMapsSourceFiles()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), $"mica_code_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempRoot);
        try
        {
            Directory.CreateDirectory(Path.Combine(tempRoot, "src"));
            Directory.CreateDirectory(Path.Combine(tempRoot, "bin"));
            Directory.CreateDirectory(Path.Combine(tempRoot, "node_modules"));
            Directory.CreateDirectory(Path.Combine(tempRoot, ".git"));
            Directory.CreateDirectory(Path.Combine(tempRoot, "screenshot"));

            File.WriteAllText(Path.Combine(tempRoot, "src", "Program.cs"), "Console.WriteLine(\"Mica\");");
            File.WriteAllText(Path.Combine(tempRoot, "bin", "Ignored.dll"), "ignored");
            File.WriteAllText(Path.Combine(tempRoot, "node_modules", "Ignored.js"), "ignored");
            File.WriteAllText(Path.Combine(tempRoot, "screenshot", "06_graph.png"), "png");

            var inspector = new CodebaseInspectorService();
            var entries = inspector.ScanDirectoryTree(tempRoot);

            Assert.Contains(entries, e => e.IsDirectory && e.Name == "src");
            Assert.Contains(entries, e => !e.IsDirectory && e.Name == "Program.cs");
            Assert.DoesNotContain(entries, e => e.Name is "bin" or "node_modules" or ".git" or "screenshot" or "Ignored.dll" or "06_graph.png");
            Assert.True(inspector.IsBinaryExtension(".png"));
            Assert.True(inspector.IsBinaryExtension(".pdf"));
            Assert.False(inspector.IsBinaryExtension(".cs"));
            Assert.False(inspector.IsBinaryExtension(".md"));
        }
        finally
        {
            if (Directory.Exists(tempRoot))
            {
                Directory.Delete(tempRoot, recursive: true);
            }
        }
    }

    [Fact]
    public void ReadCodePreview_DetectsLanguageAndSkipsBinaryFiles()
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), $"mica_preview_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempRoot);
        try
        {
            var csPath = Path.Combine(tempRoot, "Sample.cs");
            File.WriteAllLines(csPath, ["namespace Demo;", "public class Foo { }"]);

            var binPath = Path.Combine(tempRoot, "data.bin");
            File.WriteAllBytes(binPath, [0x01, 0x00, 0x02, 0x03]);

            var inspector = new CodebaseInspectorService();
            var csPreview = inspector.ReadCodePreview(csPath);
            var binPreview = inspector.ReadCodePreview(binPath);

            Assert.Equal("C#", csPreview.Language);
            Assert.Equal(2, csPreview.TotalLineCount);
            Assert.False(csPreview.IsBinary);
            Assert.True(binPreview.IsBinary);

            var symbols = inspector.ExtractSymbols(csPreview);
            Assert.Single(symbols);
            Assert.Equal("class", symbols[0].Kind);
            Assert.Equal("Foo", symbols[0].Name);
        }
        finally
        {
            if (Directory.Exists(tempRoot))
            {
                Directory.Delete(tempRoot, recursive: true);
            }
        }
    }

    [Fact]
    public void ExtractWikiLinks_ParsesTargetsAndAliasesWithoutDuplicates()
    {
        var inspector = new CodebaseInspectorService();
        var markdown = "See [[Domain Architecture]] and [[FileLink Service|File Linking]] plus [[domain architecture]] again.";

        var links = inspector.ExtractWikiLinks(markdown);

        Assert.Equal(2, links.Count);
        Assert.Equal("Domain Architecture", links[0].TargetTitle);
        Assert.Null(links[0].Alias);
        Assert.Equal("FileLink Service", links[1].TargetTitle);
        Assert.Equal("File Linking", links[1].Alias);
    }

    [Fact]
    public async Task GraphQueries_ReturnDetailedItemsAndSpaceRelations()
    {
        using var ctx = new TestWorkspaceContext();
        var s1 = await ctx.SpaceService.CreateSpaceAsync("Backend");
        var s2 = await ctx.SpaceService.CreateSpaceAsync("Desktop UI");
        await ctx.SpaceService.AddSemanticRelationAsync(s1.Id, s2.Id, "feeds");

        var item = await ctx.ItemService.CreateItemAsync("Graph Node", "Body", s1.Id);
        var fileLinkService = new FileLinkService(
            ctx.FileLinks,
            ctx.Items,
            ctx.Spaces,
            new LocalFileSystemProbe(),
            ctx.Logs,
            ctx.UnitOfWork);

        var tempFile = Path.GetTempFileName();
        try
        {
            await fileLinkService.AttachPhysicalPathAsync(tempFile, item.Id, s1.Id);
            var detailed = await ctx.Items.ListDetailedAllAsync();
            var spaceRels = await ctx.Relations.ListAllSpaceRelationsAsync();

            Assert.Single(detailed);
            Assert.Single(detailed[0].FileLinks);
            Assert.Single(detailed[0].SpaceItems);
            Assert.Single(spaceRels);
            Assert.Equal("feeds", spaceRels[0].RelationLabel);
        }
        finally
        {
            if (File.Exists(tempFile))
            {
                File.Delete(tempFile);
            }
        }
    }
}
