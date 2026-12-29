using Mica.Domain.Enums;
using Mica.Domain.Exceptions;
using Mica.Services.Security;
using Xunit;

namespace Mica.Tests;

public sealed class SandboxSecurityTests
{
    [Fact]
    public void ReadOnly_BlocksWorkspaceWrites_AndSandboxExports()
    {
        Assert.False(WorkspaceSandboxGuard.CanWriteWorkspace(WorkspacePermissionLevel.ReadOnly));
        Assert.False(WorkspaceSandboxGuard.CanWriteSandboxFiles(WorkspacePermissionLevel.ReadOnly));
        Assert.Throws<ValidationException>(() =>
            WorkspaceSandboxGuard.EnsureWorkspaceWriteAllowed(WorkspacePermissionLevel.ReadOnly, "CreateNote"));
        Assert.Throws<ValidationException>(() =>
            WorkspaceSandboxGuard.ResolveSafeSandboxFilePath(WorkspacePermissionLevel.ReadOnly, "note.md"));
    }

    [Fact]
    public void WorkspaceScoped_AllowsDbWrites_ButBlocksFileExports()
    {
        Assert.True(WorkspaceSandboxGuard.CanWriteWorkspace(WorkspacePermissionLevel.WorkspaceScoped));
        Assert.False(WorkspaceSandboxGuard.CanWriteSandboxFiles(WorkspacePermissionLevel.WorkspaceScoped));
        WorkspaceSandboxGuard.EnsureWorkspaceWriteAllowed(WorkspacePermissionLevel.WorkspaceScoped, "CreateNote");

        Assert.Throws<ValidationException>(() =>
            WorkspaceSandboxGuard.ResolveSafeSandboxFilePath(WorkspacePermissionLevel.WorkspaceScoped, "note.md"));
    }

    [Fact]
    public void SandboxExport_AllowsSafeRelativeMarkdown_AndBlocksTraversalOrExecutables()
    {
        var tempSandbox = Path.Combine(Path.GetTempPath(), $"mica_sb_{Guid.NewGuid():N}");
        try
        {
            var resolved = WorkspaceSandboxGuard.ResolveSafeSandboxFilePath(
                WorkspacePermissionLevel.SandboxExport,
                "exports/summary.md",
                tempSandbox);
            Assert.StartsWith(Path.GetFullPath(tempSandbox), resolved, StringComparison.OrdinalIgnoreCase);

            // Path traversal outside sandbox must be blocked
            Assert.Throws<ValidationException>(() =>
                WorkspaceSandboxGuard.ResolveSafeSandboxFilePath(
                    WorkspacePermissionLevel.SandboxExport,
                    "..\\escape.md",
                    tempSandbox));

            // Executable / script file extensions must be blocked even inside sandbox
            Assert.Throws<ValidationException>(() =>
                WorkspaceSandboxGuard.ResolveSafeSandboxFilePath(
                    WorkspacePermissionLevel.SandboxExport,
                    "danger.ps1",
                    tempSandbox));
        }
        finally
        {
            if (Directory.Exists(tempSandbox))
            {
                Directory.Delete(tempSandbox, recursive: true);
            }
        }
    }
}
