using System.Text;
using System.Text.Json;
using Mica.Domain.Contracts;
using Mica.Domain.Entities;
using Mica.Domain.Enums;
using Mica.Domain.Exceptions;

namespace Mica.Services.Export;

/// <summary>
/// Template base class for exporting workspace items and spaces into portable formats.
/// </summary>
public abstract class WorkspaceExporterBase : IWorkspaceExporter
{
    public abstract string FormatName { get; }

    public abstract string FileExtension { get; }

    public string ExportItem(WorkspaceItem item, IReadOnlyList<string>? tagNames = null)
    {
        ArgumentNullException.ThrowIfNull(item);
        return FormatItem(item, tagNames ?? Array.Empty<string>());
    }

    public string ExportSpace(Space space, IReadOnlyList<WorkspaceItem> items)
    {
        ArgumentNullException.ThrowIfNull(space);
        ArgumentNullException.ThrowIfNull(items);
        return FormatSpace(space, items);
    }

    protected abstract string FormatItem(WorkspaceItem item, IReadOnlyList<string> tagNames);

    protected abstract string FormatSpace(Space space, IReadOnlyList<WorkspaceItem> items);
}

/// <summary>
/// Exports workspace items and spaces to human-readable Markdown with clean front-matter metadata.
/// </summary>
public sealed class MarkdownWorkspaceExporter : WorkspaceExporterBase
{
    public override string FormatName => "Markdown";

    public override string FileExtension => ".md";

    protected override string FormatItem(WorkspaceItem item, IReadOnlyList<string> tagNames)
    {
        var sb = new StringBuilder();
        sb.AppendLine("---");
        sb.AppendLine($"id: {item.Id}");
        sb.AppendLine($"title: {item.Title}");
        if (item.IsTaskEnabled)
        {
            sb.AppendLine($"taskStatus: {item.TaskStatus}");
            sb.AppendLine($"priority: {item.Priority}");
            if (item.DueDateUtc.HasValue)
            {
                sb.AppendLine($"dueDateUtc: {item.DueDateUtc.Value:O}");
            }
        }

        if (tagNames.Count > 0)
        {
            sb.AppendLine($"tags: [{string.Join(", ", tagNames)}]");
        }

        sb.AppendLine("---");
        sb.AppendLine();
        sb.AppendLine($"# {item.Title}");
        sb.AppendLine();
        if (!string.IsNullOrWhiteSpace(item.ContentMarkdown))
        {
            sb.AppendLine(item.ContentMarkdown);
        }

        return sb.ToString();
    }

    protected override string FormatSpace(Space space, IReadOnlyList<WorkspaceItem> items)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"# Space: {space.Name}");
        if (!string.IsNullOrWhiteSpace(space.Description))
        {
            sb.AppendLine();
            sb.AppendLine(space.Description);
        }

        sb.AppendLine();
        sb.AppendLine($"Items ({items.Count}):");
        sb.AppendLine();
        foreach (var item in items)
        {
            var taskPrefix = item.IsTaskEnabled
                ? item.TaskStatus == WorkTaskStatus.Done ? "[x] " : "[ ] "
                : "- ";
            sb.AppendLine($"{taskPrefix}**{item.Title}** — {item.GetSummaryPreview(100)}");
        }

        return sb.ToString();
    }
}

/// <summary>
/// Exports workspace snapshots to structured JSON using polymorphic <see cref="IWorkspaceExporter"/>.
/// </summary>
public sealed class JsonWorkspaceExporter : WorkspaceExporterBase
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = true
    };

    public override string FormatName => "JSON";

    public override string FileExtension => ".json";

    protected override string FormatItem(WorkspaceItem item, IReadOnlyList<string> tagNames)
    {
        var dto = new
        {
            item.Id,
            item.Title,
            item.ContentMarkdown,
            item.IsTaskEnabled,
            TaskStatus = item.TaskStatus.ToString(),
            Priority = item.Priority.ToString(),
            item.DueDateUtc,
            Tags = tagNames
        };

        return JsonSerializer.Serialize(dto, SerializerOptions);
    }

    protected override string FormatSpace(Space space, IReadOnlyList<WorkspaceItem> items)
    {
        var dto = new
        {
            space.Id,
            space.Name,
            space.Description,
            Items = items.Select(i => new { i.Id, i.Title, i.IsTaskEnabled, TaskStatus = i.TaskStatus.ToString() })
        };

        return JsonSerializer.Serialize(dto, SerializerOptions);
    }
}

/// <summary>
/// Imports portable Markdown files back into Mica workspace items.
/// </summary>
public sealed class MarkdownImportService
{
    private readonly WorkspaceItemService _itemService;

    public MarkdownImportService(WorkspaceItemService itemService)
    {
        _itemService = itemService;
    }

    public async Task<WorkspaceItem> ImportMarkdownTextAsync(
        string markdownContent,
        string fallbackTitle,
        Guid? targetSpaceId = null,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(markdownContent))
        {
            throw new ValidationException("Markdown content cannot be empty.");
        }

        var (title, body, tags) = ParseMarkdown(markdownContent, fallbackTitle);
        var item = await _itemService.CreateItemAsync(title, body, targetSpaceId, ct);

        foreach (var tag in tags)
        {
            await _itemService.AddTagAsync(item.Id, tag, null, ct);
        }

        return item;
    }

    private static (string Title, string Body, List<string> Tags) ParseMarkdown(string raw, string fallbackTitle)
    {
        var lines = raw.Replace("\r\n", "\n").Split('\n').ToList();
        var tags = new List<string>();
        string? title = null;
        var startIndex = 0;

        if (lines.Count > 2 && lines[0].Trim() == "---")
        {
            var endIdx = lines.FindIndex(1, l => l.Trim() == "---");
            if (endIdx > 0)
            {
                for (var i = 1; i < endIdx; i++)
                {
                    var line = lines[i].Trim();
                    if (line.StartsWith("title:", StringComparison.OrdinalIgnoreCase))
                    {
                        title = line[6..].Trim();
                    }
                    else if (line.StartsWith("tags:", StringComparison.OrdinalIgnoreCase))
                    {
                        var tagSlice = line[5..].Trim().Trim('[', ']');
                        tags.AddRange(tagSlice
                            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                            .Where(t => !string.IsNullOrWhiteSpace(t)));
                    }
                }

                startIndex = endIdx + 1;
            }
        }

        var bodyLines = lines.Skip(startIndex).ToList();
        while (bodyLines.Count > 0 && string.IsNullOrWhiteSpace(bodyLines[0]))
        {
            bodyLines.RemoveAt(0);
        }

        if (bodyLines.Count > 0 && bodyLines[0].StartsWith("# ", StringComparison.Ordinal))
        {
            title ??= bodyLines[0][2..].Trim();
            bodyLines.RemoveAt(0);
        }

        var finalTitle = string.IsNullOrWhiteSpace(title) ? fallbackTitle : title;
        var finalBody = string.Join(Environment.NewLine, bodyLines).Trim();
        return (finalTitle, finalBody, tags);
    }
}
