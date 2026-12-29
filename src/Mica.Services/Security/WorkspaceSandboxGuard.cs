using Mica.Domain.Enums;
using Mica.Domain.Exceptions;

namespace Mica.Services.Security;

/// <summary>
/// Enforces Mica's sandbox security boundaries for both the AI Assistant and Mica CLI.
/// Prevents unauthorized mutations and strictly confines any exported/written files inside
/// %LocalAppData%\Mica\Sandbox\ to protect the host filesystem from accidental or malicious damage.
/// </summary>
public static class WorkspaceSandboxGuard
{
    public static string GetSandboxDirectory()
    {
        var dir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Mica",
            "Sandbox");
        Directory.CreateDirectory(dir);
        return dir;
    }

    public static bool CanWriteWorkspace(WorkspacePermissionLevel level)
        => level is WorkspacePermissionLevel.WorkspaceScoped or WorkspacePermissionLevel.SandboxExport;

    public static bool CanWriteSandboxFiles(WorkspacePermissionLevel level)
        => level == WorkspacePermissionLevel.SandboxExport;

    public static void EnsureWorkspaceWriteAllowed(WorkspacePermissionLevel level, string operationName)
    {
        if (!CanWriteWorkspace(level))
        {
            throw new ValidationException(
                $"Operation '{operationName}' is blocked by the current security policy ({level}). " +
                "Switch Permission Level to 'WorkspaceScoped' or 'SandboxExport' in Settings to allow workspace writes.");
        }
    }

    /// <summary>
    /// Validates and resolves a file write target strictly inside the isolated Sandbox directory.
    /// Rejects absolute paths outside the sandbox, drive roots, and path traversal sequences (..).
    /// </summary>
    public static string ResolveSafeSandboxFilePath(WorkspacePermissionLevel level, string fileNameOrRelativePath, string? sandboxRootOverride = null)
    {
        if (!CanWriteSandboxFiles(level))
        {
            throw new ValidationException(
                $"File export is blocked by the current security policy ({level}). " +
                "Switch Permission Level to 'SandboxExport' in Settings to allow isolated sandbox file writes.");
        }

        if (string.IsNullOrWhiteSpace(fileNameOrRelativePath))
        {
            throw new ValidationException("Target file name cannot be empty.");
        }

        var sandboxRoot = Path.GetFullPath(sandboxRootOverride ?? GetSandboxDirectory());
        Directory.CreateDirectory(sandboxRoot);

        // Strip any rooted prefix if caller passed just a filename; reject explicit rooted paths outside sandbox
        var candidate = Path.IsPathRooted(fileNameOrRelativePath)
            ? Path.GetFullPath(fileNameOrRelativePath)
            : Path.GetFullPath(Path.Combine(sandboxRoot, fileNameOrRelativePath));

        var normalizedRoot = sandboxRoot.EndsWith(Path.DirectorySeparatorChar)
            ? sandboxRoot
            : sandboxRoot + Path.DirectorySeparatorChar;

        if (!candidate.StartsWith(normalizedRoot, StringComparison.OrdinalIgnoreCase))
        {
            throw new ValidationException(
                $"Security Sandbox Violation: Path '{fileNameOrRelativePath}' escapes the isolated sandbox directory '{sandboxRoot}'.");
        }

        var ext = Path.GetExtension(candidate);
        if (ext.Equals(".exe", StringComparison.OrdinalIgnoreCase) ||
            ext.Equals(".bat", StringComparison.OrdinalIgnoreCase) ||
            ext.Equals(".cmd", StringComparison.OrdinalIgnoreCase) ||
            ext.Equals(".ps1", StringComparison.OrdinalIgnoreCase) ||
            ext.Equals(".vbs", StringComparison.OrdinalIgnoreCase) ||
            ext.Equals(".dll", StringComparison.OrdinalIgnoreCase))
        {
            throw new ValidationException($"Security Sandbox Violation: Writing executable or script file type '{ext}' is forbidden.");
        }

        var parentDir = Path.GetDirectoryName(candidate);
        if (!string.IsNullOrWhiteSpace(parentDir))
        {
            Directory.CreateDirectory(parentDir);
        }

        return candidate;
    }
}
