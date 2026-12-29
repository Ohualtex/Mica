using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Mica.Domain.Contracts;
using Mica.Domain.Entities;
using Mica.Domain.Enums;
using Mica.Domain.Exceptions;
using Mica.Services.Security;

namespace Mica.Services.AI;

/// <summary>
/// Shared template base class for BYOK AI providers handling prompt assembly, HTTP execution, and structured parsing.
/// </summary>
public abstract class AiProviderBase : IAiProvider
{
    private readonly HttpClient _httpClient;

    protected AiProviderBase(HttpClient httpClient)
    {
        _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
    }

    public abstract AiProviderKind ProviderKind { get; }

    public abstract string ProviderName { get; }

    public abstract string DefaultModel { get; }

    public async Task<AiResponse> ExecuteAsync(AiRequest request, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (string.IsNullOrWhiteSpace(request.ApiKey))
        {
            throw new AiProviderException("API key is not configured. Please enter your own API key in Settings.");
        }

        var systemInstruction = BuildSystemInstruction(request.TaskKind);
        var userMessage = BuildUserMessage(request);

        try
        {
            using var httpRequest = BuildHttpRequest(request, systemInstruction, userMessage);
            using var response = await _httpClient.SendAsync(httpRequest, ct);
            var rawBody = await response.Content.ReadAsStringAsync(ct);

            if (!response.IsSuccessStatusCode)
            {
                throw new AiProviderException(
                    $"{ProviderName} returned HTTP {(int)response.StatusCode}: {Truncate(rawBody, 240)}");
            }

            var text = ExtractModelText(rawBody);
            return ParseStructuredResponse(request.TaskKind, text);
        }
        catch (AiProviderException)
        {
            throw;
        }
        catch (TaskCanceledException ex) when (!ct.IsCancellationRequested)
        {
            throw new AiProviderException($"{ProviderName} request timed out.", ex);
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException)
        {
            throw new AiProviderException($"{ProviderName} communication failed: {ex.Message}", ex);
        }
    }

    protected abstract HttpRequestMessage BuildHttpRequest(
        AiRequest request,
        string systemInstruction,
        string userMessage);

    protected abstract string ExtractModelText(string rawJson);

    private static string BuildSystemInstruction(AiTaskKind taskKind) => taskKind switch
    {
        AiTaskKind.Summarize =>
            "You are Mica's workspace assistant. Summarize the provided workspace notes clearly and concisely in the same language as the content.",
        AiTaskKind.SuggestMetadata =>
            "You are Mica's workspace organizer. Respond ONLY with valid JSON containing keys: \"summary\" (string), \"tags\" (array of 1-5 short tags), and \"relations\" (array of suggested target item titles or short relation phrases). Do not invent facts.",
        AiTaskKind.AskWorkspace =>
            "You are Mica's intelligent workspace assistant. Answer using the provided workspace context, active note, open code file, and conversation history. Match the user's language, be concrete, and clearly note if something is not present in the workspace.",
        AiTaskKind.Rewrite =>
            "You are Mica's technical editor. Improve the structure, clarity, grammar, and Markdown formatting of the provided note while preserving all facts, wiki-links [[...]], and code blocks. Respond in the same language with clean Markdown ready to paste.",
        AiTaskKind.ExtractTasks =>
            "You are Mica's project planner. Extract concrete, actionable Kanban tasks from the provided workspace context. Respond ONLY with valid JSON containing keys: \"summary\" (short overview string) and \"tasks\" (array of 1-6 objects each with \"title\", \"priority\" as Low|Medium|High, and \"description\"). Match the language of the content.",
        AiTaskKind.AnalyzeCode =>
            "You are Mica's senior software engineer assistant. Analyze the provided source file for OOP design, potential bugs, edge cases, and concrete improvements. Be concise, practical, and match the user's language.",
        _ => "You are a helpful workspace assistant."
    };

    private static string BuildUserMessage(AiRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.ContextText))
        {
            return request.Prompt;
        }

        return $"[Workspace Context]\n{request.ContextText}\n\n[User Request]\n{request.Prompt}";
    }

    private static AiResponse ParseStructuredResponse(AiTaskKind taskKind, string text)
    {
        if (taskKind != AiTaskKind.SuggestMetadata && taskKind != AiTaskKind.ExtractTasks)
        {
            return new AiResponse(text.Trim(), Array.Empty<string>(), Array.Empty<string>());
        }

        var cleaned = StripCodeFences(text);
        try
        {
            using var doc = JsonDocument.Parse(cleaned);
            var root = doc.RootElement;
            var summary = root.TryGetProperty("summary", out var s) && s.ValueKind == JsonValueKind.String
                ? s.GetString() ?? string.Empty
                : cleaned;

            var tags = ReadStringArray(root, "tags");
            var relations = ReadStringArray(root, "relations");
            var tasks = ReadSuggestedTasks(root);
            return new AiResponse(summary, tags, relations, tasks);
        }
        catch (JsonException)
        {
            return new AiResponse(text.Trim(), Array.Empty<string>(), Array.Empty<string>());
        }
    }

    private static IReadOnlyList<AiSuggestedTask> ReadSuggestedTasks(JsonElement root)
    {
        if (!root.TryGetProperty("tasks", out var arr) || arr.ValueKind != JsonValueKind.Array)
        {
            return Array.Empty<AiSuggestedTask>();
        }

        var result = new List<AiSuggestedTask>();
        foreach (var el in arr.EnumerateArray())
        {
            if (el.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            var title = el.TryGetProperty("title", out var t) && t.ValueKind == JsonValueKind.String
                ? t.GetString()?.Trim() ?? string.Empty
                : string.Empty;
            if (string.IsNullOrWhiteSpace(title))
            {
                continue;
            }

            var desc = el.TryGetProperty("description", out var d) && d.ValueKind == JsonValueKind.String
                ? d.GetString()?.Trim() ?? string.Empty
                : string.Empty;
            var prioRaw = el.TryGetProperty("priority", out var p) && p.ValueKind == JsonValueKind.String
                ? p.GetString()?.Trim() ?? "Medium"
                : "Medium";
            var prio = Enum.TryParse<WorkTaskPriority>(prioRaw, true, out var parsed)
                ? parsed
                : WorkTaskPriority.Medium;

            result.Add(new AiSuggestedTask(title, prio, desc));
        }

        return result;
    }

    private static IReadOnlyList<string> ReadStringArray(JsonElement root, string propertyName)
    {
        if (!root.TryGetProperty(propertyName, out var arr) || arr.ValueKind != JsonValueKind.Array)
        {
            return Array.Empty<string>();
        }

        return arr.EnumerateArray()
            .Where(e => e.ValueKind == JsonValueKind.String)
            .Select(e => e.GetString()?.Trim() ?? string.Empty)
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static string StripCodeFences(string text)
    {
        var trimmed = text.Trim();
        if (!trimmed.StartsWith("```", StringComparison.Ordinal))
        {
            return trimmed;
        }

        var firstNewLine = trimmed.IndexOf('\n');
        var lastFence = trimmed.LastIndexOf("```", StringComparison.Ordinal);
        if (firstNewLine > 0 && lastFence > firstNewLine)
        {
            return trimmed[(firstNewLine + 1)..lastFence].Trim();
        }

        return trimmed;
    }

    private static string Truncate(string value, int maxLen)
        => value.Length <= maxLen ? value : value[..maxLen] + "...";
}

/// <summary>
/// Google Gemini REST provider passing the user's API key via the x-goog-api-key header.
/// </summary>
public sealed class GeminiAiProvider : AiProviderBase
{
    public GeminiAiProvider(HttpClient httpClient) : base(httpClient)
    {
    }

    public override AiProviderKind ProviderKind => AiProviderKind.Gemini;

    public override string ProviderName => "Google Gemini";

    public override string DefaultModel => "gemini-3.5-flash-lite";

    protected override HttpRequestMessage BuildHttpRequest(
        AiRequest request,
        string systemInstruction,
        string userMessage)
    {
        var model = string.IsNullOrWhiteSpace(request.ModelName) ? DefaultModel : request.ModelName.Trim();
        var baseUrl = string.IsNullOrWhiteSpace(request.CustomEndpoint)
            ? "https://generativelanguage.googleapis.com"
            : request.CustomEndpoint.TrimEnd('/');

        var url = $"{baseUrl}/v1beta/models/{Uri.EscapeDataString(model)}:generateContent";
        var payload = new
        {
            systemInstruction = new
            {
                parts = new[] { new { text = systemInstruction } }
            },
            contents = new[]
            {
                new
                {
                    role = "user",
                    parts = new[] { new { text = userMessage } }
                }
            }
        };

        var msg = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
        };
        msg.Headers.Add("x-goog-api-key", request.ApiKey.Trim());
        return msg;
    }

    protected override string ExtractModelText(string rawJson)
    {
        using var doc = JsonDocument.Parse(rawJson);
        if (doc.RootElement.TryGetProperty("candidates", out var candidates) &&
            candidates.GetArrayLength() > 0 &&
            candidates[0].TryGetProperty("content", out var content) &&
            content.TryGetProperty("parts", out var parts) &&
            parts.GetArrayLength() > 0 &&
            parts[0].TryGetProperty("text", out var text))
        {
            return text.GetString() ?? string.Empty;
        }

        throw new AiProviderException("Gemini response did not contain generated text.");
    }
}

/// <summary>
/// OpenAI-compatible chat completions provider (OpenAI, OpenRouter, or compatible local servers).
/// </summary>
public sealed class OpenAiCompatibleProvider : AiProviderBase
{
    public OpenAiCompatibleProvider(HttpClient httpClient) : base(httpClient)
    {
    }

    public override AiProviderKind ProviderKind => AiProviderKind.OpenAiCompatible;

    public override string ProviderName => "OpenAI Compatible";

    public override string DefaultModel => "gpt-4o-mini";

    protected override HttpRequestMessage BuildHttpRequest(
        AiRequest request,
        string systemInstruction,
        string userMessage)
    {
        var model = string.IsNullOrWhiteSpace(request.ModelName) ? DefaultModel : request.ModelName.Trim();
        var baseUrl = string.IsNullOrWhiteSpace(request.CustomEndpoint)
            ? "https://api.openai.com"
            : request.CustomEndpoint.TrimEnd('/');

        var url = $"{baseUrl}/v1/chat/completions";
        var payload = new
        {
            model,
            messages = new object[]
            {
                new { role = "system", content = systemInstruction },
                new { role = "user", content = userMessage }
            },
            temperature = 0.3
        };

        var msg = new HttpRequestMessage(HttpMethod.Post, url)
        {
            Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
        };
        msg.Headers.Authorization = new AuthenticationHeaderValue("Bearer", request.ApiKey.Trim());
        return msg;
    }

    protected override string ExtractModelText(string rawJson)
    {
        using var doc = JsonDocument.Parse(rawJson);
        if (doc.RootElement.TryGetProperty("choices", out var choices) &&
            choices.GetArrayLength() > 0 &&
            choices[0].TryGetProperty("message", out var message) &&
            message.TryGetProperty("content", out var content))
        {
            return content.GetString() ?? string.Empty;
        }

        throw new AiProviderException("OpenAI-compatible response did not contain a message content.");
    }
}

/// <summary>
/// Orchestrates BYOK AI execution over workspace context and applies user-confirmed suggestions only.
/// </summary>
public sealed class AiAssistantService
{
    private const string SecretKeyPrefix = "ai_apikey_";

    private readonly IReadOnlyDictionary<AiProviderKind, IAiProvider> _providers;
    private readonly ISecretStore _secretStore;
    private readonly IWorkspaceItemRepository _items;
    private readonly WorkspaceItemService _itemService;
    private readonly IActivityLogRepository _logs;
    private readonly IUnitOfWork _unitOfWork;

    public AiAssistantService(
        IEnumerable<IAiProvider> providers,
        ISecretStore secretStore,
        IWorkspaceItemRepository items,
        WorkspaceItemService itemService,
        IActivityLogRepository logs,
        IUnitOfWork unitOfWork)
    {
        _providers = providers.ToDictionary(p => p.ProviderKind);
        _secretStore = secretStore;
        _items = items;
        _itemService = itemService;
        _logs = logs;
        _unitOfWork = unitOfWork;
    }

    public Task SaveApiKeyAsync(AiProviderKind providerKind, string apiKey, CancellationToken ct = default)
        => _secretStore.SaveSecretAsync(GetSecretKey(providerKind), apiKey, ct);

    public Task<string?> GetApiKeyAsync(AiProviderKind providerKind, CancellationToken ct = default)
        => _secretStore.GetSecretAsync(GetSecretKey(providerKind), ct);

    public Task DeleteApiKeyAsync(AiProviderKind providerKind, CancellationToken ct = default)
        => _secretStore.DeleteSecretAsync(GetSecretKey(providerKind), ct);

    public async Task<AiResponse> RunOnItemAsync(
        AiProviderKind providerKind,
        AiTaskKind taskKind,
        Guid itemId,
        string userPrompt,
        string? modelName = null,
        string? customEndpoint = null,
        CancellationToken ct = default)
    {
        var item = await _items.GetByIdAsync(itemId, ct)
            ?? throw new EntityNotFoundException($"Workspace item '{itemId}' was not found.");

        var context = $"Title: {item.Title}\nContent:\n{item.ContentMarkdown}";
        return await ExecuteProviderAsync(providerKind, taskKind, userPrompt, context, modelName, customEndpoint, ct);
    }

    public async Task<AiResponse> AskWorkspaceAsync(
        AiProviderKind providerKind,
        string question,
        Guid? spaceId = null,
        string? modelName = null,
        string? customEndpoint = null,
        CancellationToken ct = default,
        Guid? activeItemId = null,
        string? activeCodeFilePath = null,
        string? conversationHistory = null)
    {
        var items = spaceId.HasValue
            ? await _items.GetBySpaceIdAsync(spaceId.Value, ct)
            : await _items.ListAllAsync(ct);

        var contextBuilder = new StringBuilder();
        contextBuilder.AppendLine("=== Workspace Items & Tasks ===");
        foreach (var item in items.Take(30))
        {
            var taskInfo = item.IsTaskEnabled
                ? $" [Task: {item.TaskStatus}, Priority: {item.Priority}{(item.DueDateUtc.HasValue ? $", Due: {item.DueDateUtc:yyyy-MM-dd}" : string.Empty)}]"
                : string.Empty;
            contextBuilder.AppendLine($"- {item.Title}{taskInfo}: {item.GetSummaryPreview(220)}");
        }

        if (activeItemId.HasValue)
        {
            var active = await _items.GetByIdAsync(activeItemId.Value, ct);
            if (active is not null)
            {
                contextBuilder.AppendLine();
                contextBuilder.AppendLine($"=== Active Note (Full Content): {active.Title} ===");
                contextBuilder.AppendLine(active.ContentMarkdown.Length > 4500 ? active.ContentMarkdown[..4500] : active.ContentMarkdown);
            }
        }

        if (!string.IsNullOrWhiteSpace(activeCodeFilePath) && File.Exists(activeCodeFilePath))
        {
            try
            {
                var info = new FileInfo(activeCodeFilePath);
                if (info.Length <= 256 * 1024)
                {
                    var code = await File.ReadAllTextAsync(activeCodeFilePath, ct);
                    contextBuilder.AppendLine();
                    contextBuilder.AppendLine($"=== Currently Open Code File (Read-Only): {Path.GetFileName(activeCodeFilePath)} ===");
                    contextBuilder.AppendLine(code.Length > 6000 ? code[..6000] : code);
                }
            }
            catch
            {
                // Ignore unreadable files gracefully
            }
        }

        if (!string.IsNullOrWhiteSpace(conversationHistory))
        {
            contextBuilder.AppendLine();
            contextBuilder.AppendLine("=== Recent Conversation ===");
            contextBuilder.AppendLine(conversationHistory);
        }

        return await ExecuteProviderAsync(
            providerKind,
            AiTaskKind.AskWorkspace,
            question,
            contextBuilder.ToString(),
            modelName,
            customEndpoint,
            ct);
    }

    public async Task<AiResponse> AnalyzeCodeFileAsync(
        AiProviderKind providerKind,
        string filePath,
        string prompt,
        string? modelName = null,
        string? customEndpoint = null,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
        {
            throw new ValidationException("No readable source file is currently open.");
        }

        var code = await File.ReadAllTextAsync(filePath, ct);
        var context = $"File: {Path.GetFileName(filePath)}\nPath: {filePath}\n\n```\n{(code.Length > 9000 ? code[..9000] : code)}\n```";
        return await ExecuteProviderAsync(providerKind, AiTaskKind.AnalyzeCode, prompt, context, modelName, customEndpoint, ct);
    }

    /// <summary>
    /// Creates user-approved Kanban tasks proposed by AI, strictly enforcing the active sandbox permission level.
    /// </summary>
    public async Task<IReadOnlyList<WorkspaceItem>> ApplyApprovedTasksAsync(
        IEnumerable<AiSuggestedTask> approvedTasks,
        Guid? spaceId,
        WorkspacePermissionLevel permissionLevel,
        CancellationToken ct = default)
    {
        WorkspaceSandboxGuard.EnsureWorkspaceWriteAllowed(permissionLevel, "Create AI Tasks");
        var created = new List<WorkspaceItem>();

        foreach (var task in approvedTasks)
        {
            if (string.IsNullOrWhiteSpace(task.Title))
            {
                continue;
            }

            var item = await _itemService.CreateItemAsync(task.Title.Trim(), task.Description ?? string.Empty, spaceId, ct);
            await _itemService.ConfigureTaskAsync(item.Id, true, WorkTaskStatus.Todo, task.Priority, null, ct);
            created.Add(item);
        }

        if (created.Count > 0)
        {
            await _logs.AddAsync(
                new ActivityLog(
                    AuditActionType.AiSuggestionApplied,
                    nameof(WorkspaceItem),
                    created[0].Id,
                    $"Created {created.Count} user-approved Kanban task(s) from AI extraction."),
                ct);
            await _unitOfWork.SaveChangesAsync(ct);
        }

        return created;
    }

    /// <summary>
    /// Creates a new workspace note from an AI response after explicit user confirmation.
    /// </summary>
    public async Task<WorkspaceItem> CreateNoteFromAiAsync(
        string title,
        string markdownContent,
        Guid? spaceId,
        WorkspacePermissionLevel permissionLevel,
        CancellationToken ct = default)
    {
        WorkspaceSandboxGuard.EnsureWorkspaceWriteAllowed(permissionLevel, "Create Note From AI");
        var created = await _itemService.CreateItemAsync(title, markdownContent, spaceId, ct);
        await _logs.AddAsync(
            new ActivityLog(
                AuditActionType.AiSuggestionApplied,
                nameof(WorkspaceItem),
                created.Id,
                $"Created new workspace note '{created.Title}' from AI response."),
            ct);
        await _unitOfWork.SaveChangesAsync(ct);
        return created;
    }

    /// <summary>
    /// Persists only the tags explicitly approved by the user from AI suggestions.
    /// </summary>
    public async Task ApplyApprovedTagsAsync(
        Guid itemId,
        IEnumerable<string> approvedTags,
        CancellationToken ct = default)
    {
        var tagList = approvedTags
            .Where(t => !string.IsNullOrWhiteSpace(t))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        foreach (var tag in tagList)
        {
            await _itemService.AddTagAsync(itemId, tag, null, ct);
        }

        if (tagList.Count > 0)
        {
            await _logs.AddAsync(
                new ActivityLog(
                    AuditActionType.AiSuggestionApplied,
                    nameof(WorkspaceItem),
                    itemId,
                    $"Applied {tagList.Count} user-approved AI tag suggestion(s)."),
                ct);
            await _unitOfWork.SaveChangesAsync(ct);
        }
    }

    private async Task<AiResponse> ExecuteProviderAsync(
        AiProviderKind providerKind,
        AiTaskKind taskKind,
        string prompt,
        string contextText,
        string? modelName,
        string? customEndpoint,
        CancellationToken ct)
    {
        if (!_providers.TryGetValue(providerKind, out var provider))
        {
            throw new AiProviderException($"AI provider '{providerKind}' is not registered.");
        }

        var apiKey = await _secretStore.GetSecretAsync(GetSecretKey(providerKind), ct);
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            throw new AiProviderException($"No API key saved for {provider.ProviderName}. Configure it in Settings first.");
        }

        var request = new AiRequest(
            taskKind,
            prompt,
            contextText,
            string.IsNullOrWhiteSpace(modelName) ? provider.DefaultModel : modelName,
            apiKey,
            customEndpoint);

        return await provider.ExecuteAsync(request, ct);
    }

    private static string GetSecretKey(AiProviderKind providerKind) => $"{SecretKeyPrefix}{providerKind}";
}
