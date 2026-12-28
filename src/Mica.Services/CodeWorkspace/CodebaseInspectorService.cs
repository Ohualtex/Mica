using System.Diagnostics;
using System.Text.RegularExpressions;

namespace Mica.Services.CodeWorkspace;

/// <summary>
/// Represents a file or folder inside a linked local repository without copying file contents.
/// </summary>
public sealed record CodeTreeEntry(
    string FullPath,
    string RelativePath,
    string Name,
    bool IsDirectory,
    string Extension,
    long? SizeBytes,
    int Depth);

/// <summary>
/// Lightweight read-only preview of a local source code or text file.
/// </summary>
public sealed record CodePreviewResult(
    string FilePath,
    string FileName,
    string Language,
    int TotalLineCount,
    IReadOnlyList<string> Lines,
    bool IsBinary,
    bool IsTruncated);

/// <summary>
/// Represents a parsed Obsidian-style [[Target]] or [[Target|Alias]] wiki-link inside Markdown text.
/// </summary>
public sealed record WikiLinkMatch(string TargetTitle, string? Alias);

/// <summary>
/// Represents an extracted code declaration symbol (class, interface, record, method/function) for fast codebase navigation.
/// </summary>
public sealed record CodeSymbolEntry(string Kind, string Name, int LineNumber);

/// <summary>
/// Read-only codebase explorer, lightweight previewer, wiki-link parser, and VS Code bridge.
/// </summary>
public sealed partial class CodebaseInspectorService
{
    private static readonly HashSet<string> IgnoredDirectories = new(StringComparer.OrdinalIgnoreCase)
    {
        ".git", ".vs", ".idea", "bin", "obj", "node_modules", "dist", "build",
        "packages", "__pycache__", ".venv", "venv", "TestResults", ".next",
        "screenshot", "screenshots"
    };

    private static readonly HashSet<string> BinaryExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".exe", ".dll", ".pdb", ".bin", ".obj", ".lib", ".so", ".dylib",
        ".png", ".jpg", ".jpeg", ".gif", ".ico", ".bmp", ".webp",
        ".pdf", ".zip", ".7z", ".rar", ".tar", ".gz", ".db", ".sqlite", ".woff", ".woff2"
    };

    [GeneratedRegex(@"\[\[([^\]\|\r\n]+?)(?:\|([^\]\r\n]+?))?\]\]", RegexOptions.Compiled)]
    private static partial Regex WikiLinkRegex();

    [GeneratedRegex(@"^\s*(?:public|internal|private|protected|export)?\s*(?:abstract\s+|sealed\s+|static\s+|partial\s+)?(class|interface|record|enum|struct)\s+([A-Za-z_][A-Za-z0-9_]*)", RegexOptions.Compiled)]
    private static partial Regex TypeDeclRegex();

    [GeneratedRegex(@"^\s*(?:def|async\s+def|function|export\s+function)\s+([A-Za-z_][A-Za-z0-9_]*)", RegexOptions.Compiled)]
    private static partial Regex FuncDeclRegex();

    public IReadOnlyList<CodeSymbolEntry> ExtractSymbols(CodePreviewResult preview)
    {
        if (preview.IsBinary || preview.Lines.Count == 0)
        {
            return [];
        }

        var results = new List<CodeSymbolEntry>();
        for (var i = 0; i < preview.Lines.Count; i++)
        {
            var line = preview.Lines[i];
            var typeMatch = TypeDeclRegex().Match(line);
            if (typeMatch.Success)
            {
                results.Add(new CodeSymbolEntry(typeMatch.Groups[1].Value, typeMatch.Groups[2].Value, i + 1));
                continue;
            }

            var funcMatch = FuncDeclRegex().Match(line);
            if (funcMatch.Success)
            {
                results.Add(new CodeSymbolEntry("fn", funcMatch.Groups[1].Value, i + 1));
            }
        }

        return results;
    }

    public bool IsBinaryExtension(string? extension) =>
        !string.IsNullOrEmpty(extension) && BinaryExtensions.Contains(extension);

    public IReadOnlyList<CodeTreeEntry> ScanDirectoryTree(string rootPath, int maxEntries = 350)
    {
        if (string.IsNullOrWhiteSpace(rootPath) || !Directory.Exists(rootPath))
        {
            return [];
        }

        var entries = new List<CodeTreeEntry>();
        ScanRecursive(rootPath, rootPath, depth: 0, maxDepth: 5, maxEntries, entries);
        return entries;
    }

    public CodePreviewResult ReadCodePreview(string filePath, int maxLines = 400)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
        {
            return new CodePreviewResult(
                filePath,
                Path.GetFileName(filePath),
                "Missing",
                0,
                [],
                IsBinary: false,
                IsTruncated: false);
        }

        var fileName = Path.GetFileName(filePath);
        var ext = Path.GetExtension(filePath);
        var language = MapLanguage(ext);

        if (BinaryExtensions.Contains(ext) || ContainsNullBytes(filePath))
        {
            return new CodePreviewResult(filePath, fileName, language, 0, [], IsBinary: true, IsTruncated: false);
        }

        var lines = new List<string>();
        var total = 0;
        var truncated = false;

        using var reader = new StreamReader(filePath, detectEncodingFromByteOrderMarks: true);
        while (reader.ReadLine() is { } line)
        {
            total++;
            if (lines.Count < maxLines)
            {
                lines.Add(line);
            }
            else
            {
                truncated = true;
            }
        }

        return new CodePreviewResult(filePath, fileName, language, total, lines, IsBinary: false, truncated);
    }

    public IReadOnlyList<WikiLinkMatch> ExtractWikiLinks(string? markdown)
    {
        if (string.IsNullOrWhiteSpace(markdown))
        {
            return [];
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var results = new List<WikiLinkMatch>();

        foreach (Match match in WikiLinkRegex().Matches(markdown))
        {
            var target = match.Groups[1].Value.Trim();
            var alias = match.Groups[2].Success ? match.Groups[2].Value.Trim() : null;
            if (!string.IsNullOrWhiteSpace(target) && seen.Add(target))
            {
                results.Add(new WikiLinkMatch(target, alias));
            }
        }

        return results;
    }

    public static bool TryOpenInVsCode(string targetPath, out string message)
    {
        if (string.IsNullOrWhiteSpace(targetPath))
        {
            message = "No target path selected.";
            return false;
        }

        var candidates = new List<string> { "code" };
        var localVsCode = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Programs",
            "Microsoft VS Code",
            "bin",
            "code.cmd");
        if (File.Exists(localVsCode))
        {
            candidates.Insert(0, localVsCode);
        }

        foreach (var exe in candidates)
        {
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = exe,
                    Arguments = $"\"{targetPath}\"",
                    UseShellExecute = exe == "code",
                    CreateNoWindow = true,
                    WindowStyle = ProcessWindowStyle.Hidden
                };
                var proc = Process.Start(psi);
                if (proc is not null)
                {
                    message = $"Opened in VS Code: {Path.GetFileName(targetPath)}";
                    return true;
                }
            }
            catch
            {
                // Try next launcher candidate.
            }
        }

        message = "VS Code CLI ('code') was not found. Ensure VS Code is installed and on PATH.";
        return false;
    }

    private static void ScanRecursive(
        string rootPath,
        string currentDir,
        int depth,
        int maxDepth,
        int maxEntries,
        List<CodeTreeEntry> output)
    {
        if (depth > maxDepth || output.Count >= maxEntries)
        {
            return;
        }

        try
        {
            var dirs = Directory.GetDirectories(currentDir)
                .Select(d => new DirectoryInfo(d))
                .Where(d => !IgnoredDirectories.Contains(d.Name) && !d.Name.StartsWith(".", StringComparison.Ordinal))
                .OrderBy(d => d.Name, StringComparer.OrdinalIgnoreCase);

            foreach (var dir in dirs)
            {
                if (output.Count >= maxEntries)
                {
                    return;
                }

                output.Add(new CodeTreeEntry(
                    dir.FullName,
                    Path.GetRelativePath(rootPath, dir.FullName),
                    dir.Name,
                    IsDirectory: true,
                    Extension: string.Empty,
                    SizeBytes: null,
                    depth));

                ScanRecursive(rootPath, dir.FullName, depth + 1, maxDepth, maxEntries, output);
            }

            var files = Directory.GetFiles(currentDir)
                .Select(f => new FileInfo(f))
                .OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase);

            foreach (var file in files)
            {
                if (output.Count >= maxEntries)
                {
                    return;
                }

                output.Add(new CodeTreeEntry(
                    file.FullName,
                    Path.GetRelativePath(rootPath, file.FullName),
                    file.Name,
                    IsDirectory: false,
                    file.Extension.ToLowerInvariant(),
                    file.Length,
                    depth));
            }
        }
        catch
        {
            // Skip inaccessible directories cleanly.
        }
    }

    private static bool ContainsNullBytes(string filePath)
    {
        try
        {
            Span<byte> buffer = stackalloc byte[1024];
            using var fs = File.OpenRead(filePath);
            var read = fs.Read(buffer);
            for (var i = 0; i < read; i++)
            {
                if (buffer[i] == 0)
                {
                    return true;
                }
            }
        }
        catch
        {
            return true;
        }

        return false;
    }

    private static string MapLanguage(string extension) => extension.ToLowerInvariant() switch
    {
        ".cs" => "C#",
        ".csproj" or ".sln" or ".slnx" or ".xml" or ".xaml" => "XML / .NET",
        ".ts" or ".tsx" => "TypeScript",
        ".js" or ".jsx" => "JavaScript",
        ".py" => "Python",
        ".json" => "JSON",
        ".md" or ".markdown" => "Markdown",
        ".yml" or ".yaml" => "YAML",
        ".sql" => "SQL",
        ".css" or ".scss" => "CSS",
        ".html" or ".htm" => "HTML",
        ".ps1" or ".bat" or ".cmd" or ".sh" => "Script",
        _ => "Text"
    };
}
