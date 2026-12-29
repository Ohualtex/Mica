using Mica.Domain.Contracts;
using Mica.Domain.Entities;
using Mica.Domain.Enums;
using Mica.Domain.Exceptions;

namespace Mica.Services;

/// <summary>
/// Default filesystem probe backed by <see cref="System.IO"/>.
/// </summary>
public sealed class LocalFileSystemProbe : IFileSystemProbe
{
    public FileProbeResult Probe(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return new FileProbeResult(false, false, null);
        }

        if (Directory.Exists(path))
        {
            return new FileProbeResult(true, true, null);
        }

        if (File.Exists(path))
        {
            var info = new FileInfo(path);
            return new FileProbeResult(true, false, info.Length);
        }

        return new FileProbeResult(false, false, null);
    }
}

/// <summary>
/// Manages non-copying physical file/folder links, detached link detection, and relinking.
/// </summary>
public sealed class FileLinkService
{
    private readonly IFileLinkRepository _fileLinks;
    private readonly IWorkspaceItemRepository _items;
    private readonly ISpaceRepository _spaces;
    private readonly IFileSystemProbe _probe;
    private readonly IActivityLogRepository _logs;
    private readonly IUnitOfWork _unitOfWork;

    public FileLinkService(
        IFileLinkRepository fileLinks,
        IWorkspaceItemRepository items,
        ISpaceRepository spaces,
        IFileSystemProbe probe,
        IActivityLogRepository logs,
        IUnitOfWork unitOfWork)
    {
        _fileLinks = fileLinks;
        _items = items;
        _spaces = spaces;
        _probe = probe;
        _logs = logs;
        _unitOfWork = unitOfWork;
    }

    /// <summary>
    /// Links an existing disk file or folder directly, creating a wrapper entity if none is specified.
    /// </summary>
    public async Task<FileLink> AttachPhysicalPathAsync(
        string path,
        Guid? existingItemId = null,
        Guid? initialSpaceId = null,
        CancellationToken ct = default)
    {
        var probeResult = _probe.Probe(path);
        if (!probeResult.Exists)
        {
            throw new ValidationException($"The target path does not exist on disk: '{path}'.");
        }

        WorkspaceItem item;
        if (existingItemId.HasValue)
        {
            item = await _items.GetByIdAsync(existingItemId.Value, ct)
                ?? throw new EntityNotFoundException($"Workspace item '{existingItemId.Value}' was not found.");
        }
        else
        {
            var displayName = Path.GetFileName(path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            if (string.IsNullOrWhiteSpace(displayName))
            {
                displayName = path;
            }

            item = new WorkspaceItem(displayName);
            await _items.AddAsync(item, ct);

            if (initialSpaceId.HasValue)
            {
                _ = await _spaces.GetByIdAsync(initialSpaceId.Value, ct)
                    ?? throw new EntityNotFoundException($"Space '{initialSpaceId.Value}' was not found.");
                await _spaces.AddMembershipAsync(new SpaceItem(initialSpaceId.Value, item.Id), ct);
            }
        }

        var link = new FileLink(item.Id, path, probeResult.IsDirectory, probeResult.SizeBytes);
        await _fileLinks.AddAsync(link, ct);
        await _logs.AddAsync(new ActivityLog(AuditActionType.Created, nameof(FileLink), link.Id, $"Linked external path '{link.OriginalPath}'."), ct);
        await _unitOfWork.SaveChangesAsync(ct);
        return link;
    }

    public async Task<int> VerifyAllLinksAsync(CancellationToken ct = default)
    {
        var links = await _fileLinks.ListAllAsync(ct);
        var detachedCount = 0;

        foreach (var link in links)
        {
            var probe = _probe.Probe(link.OriginalPath);
            if (!probe.Exists)
            {
                if (link.Status != FileLinkStatus.Detached)
                {
                    link.MarkDetached();
                    _fileLinks.Update(link);
                    await _logs.AddAsync(
                        new ActivityLog(AuditActionType.FileDetached, nameof(FileLink), link.Id, $"Physical target missing: '{link.OriginalPath}'."),
                        ct);
                }

                detachedCount++;
            }
            else if (link.Status == FileLinkStatus.Detached || link.LastKnownSizeBytes != probe.SizeBytes)
            {
                link.MarkActive(probe.SizeBytes);
                _fileLinks.Update(link);
            }
        }

        await _unitOfWork.SaveChangesAsync(ct);
        return detachedCount;
    }

    public async Task<FileLink> RelinkAsync(Guid linkId, string newPath, CancellationToken ct = default)
    {
        var link = await _fileLinks.GetByIdAsync(linkId, ct)
            ?? throw new EntityNotFoundException($"File link '{linkId}' was not found.");

        var probe = _probe.Probe(newPath);
        if (!probe.Exists)
        {
            throw new ValidationException($"New path does not exist on disk: '{newPath}'.");
        }

        link.Relink(newPath, probe.IsDirectory, probe.SizeBytes);
        _fileLinks.Update(link);
        await _logs.AddAsync(
            new ActivityLog(AuditActionType.FileRelinked, nameof(FileLink), link.Id, $"Relinked '{link.DisplayName}' to '{link.OriginalPath}'."),
            ct);
        await _unitOfWork.SaveChangesAsync(ct);
        return link;
    }

    /// <summary>
    /// Removes only the database reference link; the physical file or folder on disk is never modified or deleted.
    /// </summary>
    public async Task RemoveLinkAsync(Guid linkId, CancellationToken ct = default)
    {
        var link = await _fileLinks.GetByIdAsync(linkId, ct)
            ?? throw new EntityNotFoundException($"File link '{linkId}' was not found.");

        _fileLinks.RemovePermanently(link);
        await _logs.AddAsync(
            new ActivityLog(AuditActionType.PermanentlyDeleted, nameof(FileLink), link.Id, $"Removed file reference '{link.DisplayName}' (disk file untouched)."),
            ct);
        await _unitOfWork.SaveChangesAsync(ct);
    }
}
