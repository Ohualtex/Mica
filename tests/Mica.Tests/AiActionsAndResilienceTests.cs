using System.Net;
using System.Text;
using Mica.Domain.Contracts;
using Mica.Domain.Enums;
using Mica.Domain.Exceptions;
using Mica.Services;
using Mica.Services.AI;
using Mica.Services.Security;

namespace Mica.Tests;

public sealed class AiActionsAndResilienceTests
{
    private sealed class SequenceHttpHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, int, HttpResponseMessage> _responder;
        public int CallCount { get; private set; }
        public List<string> CapturedBodies { get; } = [];
        public List<Uri?> CapturedUris { get; } = [];

        public SequenceHttpHandler(Func<HttpRequestMessage, int, HttpResponseMessage> responder)
        {
            _responder = responder;
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            CallCount++;
            CapturedUris.Add(request.RequestUri);
            if (request.Content is not null)
            {
                CapturedBodies.Add(await request.Content.ReadAsStringAsync(cancellationToken));
            }
            return _responder(request, CallCount);
        }
    }

    private static HttpResponseMessage GeminiOk(string text)
    {
        var escaped = System.Text.Json.JsonSerializer.Serialize(text);
        var json = $$"""
        {
          "candidates": [
            {
              "content": {
                "parts": [ { "text": {{escaped}} } ]
              }
            }
          ]
        }
        """;
        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };
    }

    [Fact]
    public async Task AskWorkspace_ParsesMicaActionBlock_AndStripsRawJsonFromVisibleText()
    {
        using var ctx = new TestWorkspaceContext();
        var item = await ctx.ItemService.CreateItemAsync("Başlıksız Not", "Örnek not");
        var secrets = new InMemorySecretStore();

        const string modelReply = """
        Notu güncelleyip yeni görev oluşturmak için onaylayabilirsiniz.

        ```mica-action
        {"actions":[
          {"type":"update_note","summary":"Başlıksız Not içeriğini güncelle","params":{"itemTitle":"Başlıksız Not","appendBody":"Görsel yorumu eklendi."}},
          {"type":"create_task","summary":"Sunum görevi oluştur","params":{"title":"Sunum Provası","priority":"High"}}
        ]}
        ```
        """;

        var handler = new SequenceHttpHandler((_, _) => GeminiOk(modelReply));
        using var http = new HttpClient(handler);
        var ai = new AiAssistantService([new GeminiAiProvider(http)], secrets, ctx.Items, ctx.ItemService, ctx.Logs, ctx.UnitOfWork);
        await ai.SaveApiKeyAsync(AiProviderKind.Gemini, "test-key");

        var res = await ai.AskWorkspaceAsync(AiProviderKind.Gemini, "Notu güncelle ve görev aç", activeItemId: item.Id);

        Assert.DoesNotContain("```mica-action", res.Content);
        Assert.Contains("onaylayabilirsiniz", res.Content);
        Assert.NotNull(res.ProposedActions);
        Assert.Equal(2, res.ProposedActions!.Count);
        Assert.Equal("update_note", res.ProposedActions[0].ActionType);
        Assert.Equal("Başlıksız Not", res.ProposedActions[0].Parameters["itemTitle"]);
        Assert.Equal("create_task", res.ProposedActions[1].ActionType);
        Assert.Equal("High", res.ProposedActions[1].Parameters["priority"]);
    }

    [Fact]
    public async Task AskWorkspace_IncludesSpacesRelationsAndFileLinksInContext()
    {
        using var ctx = new TestWorkspaceContext();
        var space = await ctx.SpaceService.CreateSpaceAsync("YMH219");
        var n1 = await ctx.ItemService.CreateItemAsync("Mica Mimarisi", "Katmanlı yapı.", space.Id);
        var n2 = await ctx.ItemService.CreateItemAsync("OOP Kalıtım", "BaseEntity.", space.Id);
        await ctx.ItemService.AddRelationAsync(n1.Id, n2.Id, "açıklar");

        var tempFile = Path.GetTempFileName();
        try
        {
            var flService = new FileLinkService(ctx.FileLinks, ctx.Items, ctx.Spaces, new LocalFileSystemProbe(), ctx.Logs, ctx.UnitOfWork);
            await flService.AttachPhysicalPathAsync(tempFile, n1.Id);

            var handler = new SequenceHttpHandler((_, _) => GeminiOk("Bağlar tarandı."));
            using var http = new HttpClient(handler);
            var secrets = new InMemorySecretStore();
            var ai = new AiAssistantService([new GeminiAiProvider(http)], secrets, ctx.Items, ctx.ItemService, ctx.Logs, ctx.UnitOfWork);
            await ai.SaveApiKeyAsync(AiProviderKind.Gemini, "test-key");

            _ = await ai.AskWorkspaceAsync(AiProviderKind.Gemini, "Bağları tara");

            var sentBody = Assert.Single(handler.CapturedBodies);
            Assert.Contains("YMH219", sentBody);
            Assert.Contains("Mica Mimarisi --[", sentBody);
            Assert.Contains("OOP Kal", sentBody);
            Assert.Contains(Path.GetFileName(tempFile), sentBody);
        }
        finally
        {
            if (File.Exists(tempFile)) File.Delete(tempFile);
        }
    }

    [Fact]
    public async Task GeminiProvider_RetriesOnHttp503_AndSucceedsOnNextAttempt()
    {
        var handler = new SequenceHttpHandler((_, attempt) =>
        {
            if (attempt == 1)
            {
                return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
                {
                    Content = new StringContent("""{"error":{"code":503,"status":"UNAVAILABLE"}}""", Encoding.UTF8, "application/json")
                };
            }
            return GeminiOk("İkinci denemede başarılı yanıt.");
        });

        using var http = new HttpClient(handler);
        var gemini = new GeminiAiProvider(http);

        var res = await gemini.ExecuteAsync(new AiRequest(
            AiTaskKind.AskWorkspace,
            "Merhaba",
            string.Empty,
            "gemini-3.5-flash-lite",
            "test-key"));

        Assert.Equal(2, handler.CallCount);
        Assert.Equal("İkinci denemede başarılı yanıt.", res.Content);
    }

    [Fact]
    public async Task GeminiProvider_AllAttempts503_ThrowsFriendlyErrorWithoutRawJson()
    {
        var handler = new SequenceHttpHandler((_, _) => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
        {
            Content = new StringContent("""{"error":{"code":503,"message":"High demand","status":"UNAVAILABLE"}}""", Encoding.UTF8, "application/json")
        });

        using var http = new HttpClient(handler);
        var gemini = new GeminiAiProvider(http);

        var ex = await Assert.ThrowsAsync<AiProviderException>(() => gemini.ExecuteAsync(new AiRequest(
            AiTaskKind.AskWorkspace,
            "Test",
            string.Empty,
            "gemini-3.5-flash-lite",
            "test-key")));

        Assert.True(handler.CallCount >= 2);
        Assert.Contains("HTTP 503", ex.Message);
        Assert.DoesNotContain("\"status\":", ex.Message);
    }

    [Fact]
    public async Task OpenAiCompatibleProvider_ExtractsStructuredKanbanTasks()
    {
        const string openAiJson = """
        {
          "choices": [
            {
              "message": {
                "content": "{\"summary\":\"2 görev çıkarıldı\",\"tasks\":[{\"title\":\"UML Çiz\",\"priority\":\"High\",\"description\":\"5 diyagram\"},{\"title\":\"PDF Üret\",\"priority\":\"Medium\",\"description\":\"A4 rapor\"}]}"
              }
            }
          ]
        }
        """;

        var handler = new SequenceHttpHandler((req, _) =>
        {
            Assert.Equal("Bearer", req.Headers.Authorization?.Scheme);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(openAiJson, Encoding.UTF8, "application/json")
            };
        });

        using var http = new HttpClient(handler);
        var provider = new OpenAiCompatibleProvider(http);
        var res = await provider.ExecuteAsync(new AiRequest(
            AiTaskKind.ExtractTasks,
            "Extract tasks",
            "Notes about UML and PDF",
            "gpt-4o-mini",
            "sk-test"));

        Assert.Equal("2 görev çıkarıldı", res.Content);
        Assert.NotNull(res.SuggestedTasks);
        Assert.Equal(2, res.SuggestedTasks!.Count);
        Assert.Equal(WorkTaskPriority.High, res.SuggestedTasks[0].Priority);
        Assert.Equal("UML Çiz", res.SuggestedTasks[0].Title);
    }

    [Fact]
    public async Task ApplyApprovedTasks_EnforcesSandboxReadOnly_AndCreatesTasksWhenAllowed()
    {
        using var ctx = new TestWorkspaceContext();
        var space = await ctx.SpaceService.CreateSpaceAsync("Sprint");
        using var http = new HttpClient();
        var ai = new AiAssistantService([new GeminiAiProvider(http)], new InMemorySecretStore(), ctx.Items, ctx.ItemService, ctx.Logs, ctx.UnitOfWork);

        var tasks = new[]
        {
            new AiSuggestedTask("Unit Test Yaz", WorkTaskPriority.High, "Kapsamı artır")
        };

        await Assert.ThrowsAsync<ValidationException>(() =>
            ai.ApplyApprovedTasksAsync(tasks, space.Id, WorkspacePermissionLevel.ReadOnly));

        var created = await ai.ApplyApprovedTasksAsync(tasks, space.Id, WorkspacePermissionLevel.WorkspaceScoped);
        var task = Assert.Single(created);
        Assert.True(task.IsTaskEnabled);
        Assert.Equal(WorkTaskPriority.High, task.Priority);
        Assert.Equal(WorkTaskStatus.Todo, task.TaskStatus);
    }

    [Fact]
    public async Task CreateNoteFromAi_EnforcesSandbox_AndPersistsNote()
    {
        using var ctx = new TestWorkspaceContext();
        using var http = new HttpClient();
        var ai = new AiAssistantService([new GeminiAiProvider(http)], new InMemorySecretStore(), ctx.Items, ctx.ItemService, ctx.Logs, ctx.UnitOfWork);

        await Assert.ThrowsAsync<ValidationException>(() =>
            ai.CreateNoteFromAiAsync("AI Özeti", "İçerik", null, WorkspacePermissionLevel.ReadOnly));

        var note = await ai.CreateNoteFromAiAsync("AI Özeti", "İçerik", null, WorkspacePermissionLevel.WorkspaceScoped);
        var loaded = await ctx.Items.GetByIdAsync(note.Id);
        Assert.NotNull(loaded);
        Assert.Equal("AI Özeti", loaded!.Title);
    }
}
