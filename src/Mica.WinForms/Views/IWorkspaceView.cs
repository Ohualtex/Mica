using Mica.Domain.Contracts;
using Mica.Domain.Entities;
using Mica.WinForms.Infrastructure;

namespace Mica.WinForms.Views;

/// <summary>
/// Supported presentation modes for the central workspace area.
/// Switching views never mutates or copies underlying content.
/// </summary>
public enum WorkspaceViewMode
{
    Editor = 0,
    Grid = 1,
    Board = 2,
    Graph = 3
}

/// <summary>
/// Flat view projection row bound to DevExpress GridControl and TileView surfaces.
/// </summary>
public sealed class WorkspaceItemRow
{
    public Guid Id { get; init; }
    public string Title { get; init; } = string.Empty;
    public string Preview { get; init; } = string.Empty;
    public bool IsTaskEnabled { get; init; }
    public string TaskStatusText { get; init; } = string.Empty;
    public string PriorityText { get; init; } = string.Empty;
    public DateTime? DueDateUtc { get; init; }
    public DateTime UpdatedAtUtc { get; init; }
    public int FileCount { get; init; }
    public int DetachedFileCount { get; init; }
    public bool IsDeleted { get; init; }

    public string FileBadge => FileCount == 0
        ? "-"
        : DetachedFileCount > 0 ? $"{FileCount} ({DetachedFileCount} !)" : FileCount.ToString();

    public static WorkspaceItemRow FromEntity(WorkspaceItem item) => new()
    {
        Id = item.Id,
        Title = item.Title,
        Preview = item.GetSummaryPreview(110),
        IsTaskEnabled = item.IsTaskEnabled,
        TaskStatusText = item.IsTaskEnabled ? item.TaskStatus.ToString() : "-",
        PriorityText = item.IsTaskEnabled ? item.Priority.ToString() : "-",
        DueDateUtc = item.DueDateUtc,
        UpdatedAtUtc = item.UpdatedAtUtc,
        FileCount = item.FileLinks.Count,
        DetachedFileCount = item.FileLinks.Count(f => f.Status == Domain.Enums.FileLinkStatus.Detached),
        IsDeleted = item.IsDeleted
    };
}

/// <summary>
/// Polymorphic contract implemented by every interchangeable workspace view control.
/// </summary>
public interface IWorkspaceView
{
    WorkspaceViewMode ViewMode { get; }

    Control AsControl { get; }

    event EventHandler<Guid>? ItemSelected;

    event EventHandler<Guid>? ItemActivated;

    void BindItems(IReadOnlyList<WorkspaceItemRow> rows, WorkspaceItem? selectedItem);

    void ApplyTheme(MicaThemeManager theme);

    void ApplyLocalization(ILocalizationService localization);
}
