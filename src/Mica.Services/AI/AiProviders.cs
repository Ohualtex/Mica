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

        var candidateModels = BuildCandidateModels(request.ModelName);
        Exception? lastTransient = null;

        for (var attempt = 0; attempt < candidateModels.Count; attempt++)
        {
            var attemptReq = request with { ModelName = candidateModels[attempt] };
            try
            {
                using var httpRequest = BuildHttpRequest(attemptReq, systemInstruction, userMessage);
                using var response = await _httpClient.SendAsync(httpRequest, ct);
                var rawBody = await response.Content.ReadAsStringAsync(ct);

                var code = (int)response.StatusCode;
                if ((code == 503 || code == 429 || code == 500) && attempt + 1 < candidateModels.Count)
                {
                    lastTransient = new AiProviderException(FormatFriendlyHttpError(ProviderName, code, rawBody));
                    await Task.Delay(attempt == 0 ? 950 : 1600, ct);
                    continue;
                }

                if (!response.IsSuccessStatusCode)
                {
                    throw new AiProviderException(FormatFriendlyHttpError(ProviderName, code, rawBody));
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
                lastTransient = new AiProviderException($"{ProviderName} isteği zaman aşımına uğradı / request timed out.", ex);
                if (attempt + 1 < candidateModels.Count)
                {
                    await Task.Delay(800, ct);
                    continue;
                }

                throw lastTransient;
            }
            catch (Exception ex) when (ex is HttpRequestException or JsonException)
            {
                throw new AiProviderException($"{ProviderName} bağlantı hatası: {ex.Message}", ex);
            }
        }

        throw lastTransient ?? new AiProviderException($"{ProviderName} şu an yanıt veremedi. Lütfen tekrar deneyin.");
    }

    protected virtual IReadOnlyList<string> BuildCandidateModels(string requestedModel)
    {
        var primary = string.IsNullOrWhiteSpace(requestedModel) ? DefaultModel : requestedModel.Trim();
        if (ProviderKind == AiProviderKind.Gemini)
        {
            var list = new List<string> { primary, primary };
            foreach (var fb in new[] { "gemini-2.5-flash", "gemini-2.5-flash-lite" })
            {
                if (!string.Equals(primary, fb, StringComparison.OrdinalIgnoreCase))
                {
                    list.Add(fb);
                }
            }
            return list;
        }

        return [primary, primary];
    }

    private static string FormatFriendlyHttpError(string providerName, int statusCode, string rawBody)
    {
        if (statusCode == 503)
        {
            return $"{providerName} sunucusu şu an geçici olarak yoğun (HTTP 503). Otomatik yeniden denemeler tükendi; birkaç saniye sonra tekrar dene veya Ayarlar'dan alternatif model seç.";
        }

        if (statusCode == 429)
        {
            return $"{providerName} hız/kota sınırına ulaşıldı (HTTP 429). Kısa süre bekleyip tekrar dene.";
        }

        if (statusCode == 401 || statusCode == 403)
        {
            return $"{providerName} API anahtarı geçersiz veya yetkisiz (HTTP {statusCode}). Ayarlar → Yapay Zeka bölümünden anahtarı kontrol et.";
        }

        return $"{providerName} HTTP {statusCode} hatası döndürdü: {Truncate(rawBody, 180)}";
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
            """
            You are Mica's intelligent workspace assistant. Match the user's language, be concise, concrete, and ground all answers in the provided workspace items, spaces, semantic relations, physical file links, active note, open code file, and conversation history.
            Mica real UI shortcuts: Ctrl+N (New Note), Ctrl+O or Drag-and-Drop (Link physical file without copying), [[Note Title]] (Wiki-Link), Ctrl+K (Quick Switcher).
            Mica real CLI commands (NEVER invent fake flags): mica status, mica spaces, mica list --tasks, mica new "Title" [--task] [--priority High|Medium|Low] [--space "Name"], mica link "C:\full\path" [--item "Title"], mica verify, mica export "Title".
            When the user asks you to PERFORM an action inside Mica (create or update/append a note, create a task, create a space, link two notes/items, add a tag, assign an item to a space, link/attach a physical file to a note, or verify file links), write a brief helpful response AND append a fenced ```mica-action JSON block so the user can approve and execute it with one click:
            ```mica-action
            {"actions":[{"type":"create_note|update_note|create_task|create_space|add_relation|add_tag|assign_space|link_file|verify_links","summary":"Short human description","params":{"key":"value"}}]}
            ```
            Action parameter keys:
            - create_note: title, body, space (optional)
            - update_note: itemTitle, appendBody (text to append to existing note) or body (full replacement)
            - create_task: title, body (optional), priority (Low|Medium|High), space (optional)
            - create_space: name, parentSpace (optional)
            - add_relation: sourceTitle, targetTitle, label
            - add_tag: itemTitle, tag
            - assign_space: itemTitle, spaceName
            - link_file: itemTitle, path (optional full path if known), fileNameHint (e.g. "panorama.png")
            - verify_links: (no params needed)
            Only include ```mica-action when the user actually asks to create, link, tag, verify, or modify something in Mica.
            """,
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
        if (taskKind == AiTaskKind.AskWorkspace)
        {
            var (cleanText, actions) = ExtractProposedActions(text);
            return new AiResponse(cleanText, Array.Empty<string>(), Array.Empty<string>(), null, actions);
        }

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

    private static (string CleanText, IReadOnlyList<AiProposedAction> Actions) ExtractProposedActions(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return (string.Empty, Array.Empty<AiProposedAction>());
        }

        const string marker = "```mica-action";
        var startIdx = raw.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
        if (startIdx < 0)
        {
            return (raw.Trim(), Array.Empty<AiProposedAction>());
        }

        var jsonStart = raw.IndexOf('\n', startIdx);
        if (jsonStart < 0)
        {
            return (raw.Trim(), Array.Empty<AiProposedAction>());
        }

        var endIdx = raw.IndexOf("```", jsonStart + 1, StringComparison.Ordinal);
        if (endIdx < 0)
        {
            return (raw.Trim(), Array.Empty<AiProposedAction>());
        }

        var json = raw.Substring(jsonStart + 1, endIdx - jsonStart - 1).Trim();
        var visibleText = (raw[..startIdx] + raw[(endIdx + 3)..]).Trim();
        var actions = new List<AiProposedAction>();

        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.TryGetProperty("actions", out var arr) && arr.ValueKind == JsonValueKind.Array)
            {
                foreach (var el in arr.EnumerateArray())
                {
                    var type = el.TryGetProperty("type", out var t) && t.ValueKind == JsonValueKind.String
                        ? t.GetString()?.Trim().ToLowerInvariant() ?? string.Empty
                        : string.Empty;
                    if (string.IsNullOrWhiteSpace(type))
                    {
                        continue;
                    }

                    var summary = el.TryGetProperty("summary", out var s) && s.ValueKind == JsonValueKind.String
                        ? s.GetString()?.Trim() ?? type
                        : type;

                    var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    if (el.TryGetProperty("params", out var pObj) && pObj.ValueKind == JsonValueKind.Object)
                    {
                        foreach (var prop in pObj.EnumerateObject())
                        {
                            if (prop.Value.ValueKind == JsonValueKind.String)
                            {
                                dict[prop.Name] = prop.Value.GetString() ?? string.Empty;
                            }
                            else if (prop.Value.ValueKind != JsonValueKind.Null)
                            {
                                dict[prop.Name] = prop.Value.ToString();
                            }
                        }
                    }

                    actions.Add(new AiProposedAction(type, summary, dict));
                }
            }
        }
        catch (JsonException)
        {
            // Fall back gracefully if model emitted malformed JSON
        }

        return (string.IsNullOrWhiteSpace(visibleText) && actions.Count > 0
            ? string.Join(Environment.NewLine, actions.Select(a => "• " + a.Summary))
            : visibleText, actions);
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
        var allDetailed = await _items.ListDetailedAllAsync(ct);
        var items = spaceId.HasValue
            ? allDetailed.Where(i => i.SpaceItems.Any(si => si.SpaceId == spaceId.Value)).ToList()
            : allDetailed.ToList();

        var contextBuilder = new StringBuilder();

        // Spaces list
        var distinctSpaces = allDetailed
            .SelectMany(i => i.SpaceItems)
            .Where(si => si.Space is not null)
            .Select(si => si.Space!.Name)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(n => n)
            .ToList();
        if (distinctSpaces.Count > 0)
        {
            contextBuilder.AppendLine("=== Workspace Spaces ===");
            contextBuilder.AppendLine(string.Join(", ", distinctSpaces));
            contextBuilder.AppendLine();
        }

        contextBuilder.AppendLine("=== Workspace Items & Tasks ===");
        foreach (var item in items.Take(35))
        {
            var taskInfo = item.IsTaskEnabled
                ? $" [Task: {item.TaskStatus}, Priority: {item.Priority}{(item.DueDateUtc.HasValue ? $", Due: {item.DueDateUtc:yyyy-MM-dd}" : string.Empty)}]"
                : string.Empty;
            var spaceNames = item.SpaceItems.Where(si => si.Space is not null).Select(si => si.Space!.Name).ToList();
            var spaceInfo = spaceNames.Count > 0 ? $" [Spaces: {string.Join(", ", spaceNames)}]" : string.Empty;
            contextBuilder.AppendLine($"- {item.Title}{taskInfo}{spaceInfo}: {item.GetSummaryPreview(180)}");
        }

        // Semantic Relations across items
        var itemTitleById = allDetailed.ToDictionary(i => i.Id, i => i.Title);
        var relations = allDetailed
            .SelectMany(i => i.OutgoingRelations.Select(r =>
            {
                var target = r.TargetItem?.Title ?? (itemTitleById.TryGetValue(r.TargetItemId, out var tt) ? tt : r.TargetItemId.ToString());
                return $"- {i.Title} --[{r.RelationLabel}]--> {target}";
            }))
            .Take(50)
            .ToList();
        if (relations.Count > 0)
        {
            contextBuilder.AppendLine();
            contextBuilder.AppendLine("=== Semantic Item Relations ===");
            foreach (var rel in relations)
            {
                contextBuilder.AppendLine(rel);
            }
        }

        // Physical File Links across items
        var fileLinks = allDetailed
            .SelectMany(i => i.FileLinks.Select(f =>
                $"- {f.DisplayName} [{f.Status}] -> {f.OriginalPath} (linked to: {i.Title})"))
            .Take(40)
            .ToList();
        if (fileLinks.Count > 0)
        {
            contextBuilder.AppendLine();
            contextBuilder.AppendLine("=== Physical File Links (Non-Copying References) ===");
            foreach (var fl in fileLinks)
            {
                contextBuilder.AppendLine(fl);
            }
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
