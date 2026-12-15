using System.Net;
using System.Text;
using Mica.Domain.Contracts;
using Mica.Domain.Entities;
using Mica.Domain.Enums;
using Mica.Domain.Exceptions;
using Mica.Services.AI;
using Mica.Services.Export;
using Mica.Services.Localization;
using Mica.Services.Security;

namespace Mica.Tests;

public sealed class ExportAiAndLocalizationTests
{
    private sealed class StubHttpMessageHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _responder;

        public StubHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responder)
        {
            _responder = responder;
        }

        public HttpRequestMessage? LastRequest { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            LastRequest = request;
            return Task.FromResult(_responder(request));
        }
    }

    [Fact]
    public async Task MarkdownExportAndImport_RoundTripsTitleTagsAndBody()
    {
        using var ctx = new TestWorkspaceContext();
        var item = await ctx.ItemService.CreateItemAsync("OOP Principles", "Encapsulation and polymorphism.");
        var exporter = new MarkdownWorkspaceExporter();

        var markdown = exporter.ExportItem(item, ["oop", "csharp"]);
        Assert.Contains("# OOP Principles", markdown);
        Assert.Contains("tags: [oop, csharp]", markdown);

        var importer = new MarkdownImportService(ctx.ItemService);
        var imported = await importer.ImportMarkdownTextAsync(markdown, "Fallback");
        var detailed = await ctx.Items.GetDetailedByIdAsync(imported.Id);

        Assert.NotNull(detailed);
        Assert.Equal("OOP Principles", detailed.Title);
        Assert.Contains("Encapsulation and polymorphism.", detailed.ContentMarkdown);
        Assert.Equal(2, detailed.ItemTags.Count);
    }

    [Fact]
    public void PolymorphicExporters_ProduceExpectedFormats()
    {
        var item = new WorkspaceItem("Architecture", "Layered structure.");
        IWorkspaceExporter[] exporters =
        [
            new MarkdownWorkspaceExporter(),
            new JsonWorkspaceExporter()
        ];

        var outputs = exporters.Select(e => e.ExportItem(item)).ToList();

        Assert.Contains("# Architecture", outputs[0]);
        Assert.Contains("\"Title\": \"Architecture\"", outputs[1]);
    }

    [Fact]
    public async Task AiAssistant_WithUserApiKey_ParsesAndAppliesApprovedTagsOnly()
    {
        using var ctx = new TestWorkspaceContext();
        var item = await ctx.ItemService.CreateItemAsync("Entity Framework", "SQLite relational mapping notes.");
        var secrets = new InMemorySecretStore();

        var handler = new StubHttpMessageHandler(_ =>
        {
            const string json = """
            {
              "candidates": [
                {
                  "content": {
                    "parts": [
                      {
                        "text": "{\"summary\":\"SQLite ORM notes.\",\"tags\":[\"ef-core\",\"sqlite\"],\"relations\":[\"Database Design\"]}"
                      }
                    ]
                  }
                }
              ]
            }
            """;
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(json, Encoding.UTF8, "application/json")
            };
        });

        using var httpClient = new HttpClient(handler);
        var gemini = new GeminiAiProvider(httpClient);
        var aiService = new AiAssistantService(
            [gemini],
            secrets,
            ctx.Items,
            ctx.ItemService,
            ctx.Logs,
            ctx.UnitOfWork);

        await Assert.ThrowsAsync<AiProviderException>(() =>
            aiService.RunOnItemAsync(AiProviderKind.Gemini, AiTaskKind.SuggestMetadata, item.Id, "Suggest tags"));

        await aiService.SaveApiKeyAsync(AiProviderKind.Gemini, "user-secret-key");
        var response = await aiService.RunOnItemAsync(
            AiProviderKind.Gemini,
            AiTaskKind.SuggestMetadata,
            item.Id,
            "Suggest tags");

        Assert.NotNull(handler.LastRequest);
        Assert.True(handler.LastRequest!.Headers.Contains("x-goog-api-key"));
        Assert.Equal(["ef-core", "sqlite"], response.SuggestedTags);

        var beforeApproval = await ctx.Items.GetDetailedByIdAsync(item.Id);
        Assert.Empty(beforeApproval!.ItemTags);

        await aiService.ApplyApprovedTagsAsync(item.Id, ["ef-core"]);
        var afterApproval = await ctx.Items.GetDetailedByIdAsync(item.Id);
        var appliedTag = Assert.Single(afterApproval!.ItemTags);
        Assert.Equal("ef-core", appliedTag.Tag!.Name);
    }

    [Fact]
    public void LocalizationService_DefaultsToEnglish_AndSwitchesToTurkish()
    {
        var loc = new LocalizationService();
        var eventCount = 0;
        loc.LanguageChanged += (_, _) => eventCount++;

        Assert.Equal("en", loc.CurrentLanguage);
        Assert.Equal("New Note / Item", loc.GetString("Action.NewItem"));

        loc.SetLanguage("tr");
        Assert.Equal("tr", loc.CurrentLanguage);
        Assert.Equal("Yeni Not / Öğe", loc.GetString("Action.NewItem"));
        Assert.Equal(1, eventCount);
    }
}
