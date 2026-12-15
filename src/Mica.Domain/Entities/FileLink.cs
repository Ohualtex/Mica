using Mica.Domain.Enums;

namespace Mica.Domain.Entities;

/// <summary>
/// Non-copying reference to a physical file or directory on disk.
/// Preserves identity and enters Detached status if the external target disappears.
/// </summary>
public class FileLink : BaseEntity
{
    protected FileLink()
    {
        OriginalPath = string.Empty;
        DisplayName = string.Empty;
    }

    public FileLink(
        Guid workspaceItemId,
        string originalPath,
        bool isDirectory,
        long? lastKnownSizeBytes = null)
    {
        WorkspaceItemId = workspaceItemId;
        OriginalPath = RequireNonEmpty(originalPath, nameof(OriginalPath), 1024);
        DisplayName = ExtractDisplayName(OriginalPath);
        IsDirectory = isDirectory;
        LastKnownSizeBytes = lastKnownSizeBytes;
        Status = FileLinkStatus.Active;
        LastVerifiedAtUtc = DateTime.UtcNow;
    }

    public Guid WorkspaceItemId { get; private set; }

    public WorkspaceItem? WorkspaceItem { get; private set; }

    public string OriginalPath { get; private set; }

    public string DisplayName { get; private set; }

    public bool IsDirectory { get; private set; }

    public long? LastKnownSizeBytes { get; private set; }

    public FileLinkStatus Status { get; private set; }

    public DateTime LastVerifiedAtUtc { get; private set; }

    public void MarkDetached()
    {
        Status = FileLinkStatus.Detached;
        LastVerifiedAtUtc = DateTime.UtcNow;
        Touch();
    }

    public void MarkActive(long? sizeBytes = null)
    {
        Status = FileLinkStatus.Active;
        if (sizeBytes.HasValue)
        {
            LastKnownSizeBytes = sizeBytes;
        }

        LastVerifiedAtUtc = DateTime.UtcNow;
        Touch();
    }

    public void Relink(string newPath, bool isDirectory, long? sizeBytes = null)
    {
        OriginalPath = RequireNonEmpty(newPath, nameof(OriginalPath), 1024);
        DisplayName = ExtractDisplayName(OriginalPath);
        IsDirectory = isDirectory;
        LastKnownSizeBytes = sizeBytes;
        Status = FileLinkStatus.Active;
        LastVerifiedAtUtc = DateTime.UtcNow;
        Touch();
    }

    private static string ExtractDisplayName(string path)
    {
        var trimmed = path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var fileName = Path.GetFileName(trimmed);
        return string.IsNullOrWhiteSpace(fileName) ? trimmed : fileName;
    }
}
