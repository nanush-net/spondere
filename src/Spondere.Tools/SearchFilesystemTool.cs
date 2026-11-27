using System.Text;
using Spondere.Abstractions.Capabilities;
using Spondere.Abstractions.Capabilities.Interfaces;
using Spondere.Abstractions.Infrastructure;
using Spondere.Abstractions.Tools;

namespace Spondere.Tools;

/// <summary>Searches a directory tree for entries whose name contains a literal substring.</summary>
public class SearchFilesystemTool : ITool
{
    private readonly int _maxSearchResults;

    /// <summary>Creates the tool.</summary>
    /// <param name="maxSearchResults">The maximum number of matches to return.</param>
    public SearchFilesystemTool(int maxSearchResults)
    {
        _maxSearchResults = maxSearchResults;
    }

    public ToolDescriptor Descriptor { get; } = new (
        ToolName: "search_filesystem",
        DisplayName: "Search Filesystem",
        Description: "Search a directory tree for files and directories",
        Parameters:
        [
            new ToolParameterDeclaration("path", "The root directory to search under", typeof(string).FullName!, true, ResourceTypes.Path, "read"),
            new ToolParameterDeclaration("query", "The literal case-sensitive substring to match against", typeof(string).FullName!, true),
            new ToolParameterDeclaration("extensions", "Comma-separated file extensions to include, e.g. \"cs,ts,md\". Leading dots and asterisks are ignored. Omit to search all files types", typeof(string).FullName!, false)
        ],
        Category: "Filesystem",
        Capabilities: Capability.Use<IFileSystemAccess>()
        );

    /// <inheritdoc/>
    public async Task<ToolResult> ExecuteAsync(IToolContext toolContext, CancellationToken cancellationToken)
    {
        ToolParameterReader reader = new ToolParameterReader(toolContext.ParameterValues)
            .GetRequired("path", out string? path)
            .GetRequired("query", out string? query)
            .GetOptional("extensions", out string? extensions);

        if (reader.HasFailures)
            return ToolResult.Fail(reader.FailureReasons);

        if (!toolContext.TryGetCapability(out IFileSystemAccess? fsAccess))
            return ToolResult.Fail("could not get the FileSystemAccess capability");

        IFileSystemAccess fs = fsAccess!;
        HashSet<string> extensionFilter = NormalizeExtensions(extensions);

        EnumerationOptions options = new()
        {
            RecurseSubdirectories = true,
            IgnoreInaccessible = true,
        };

        FSAccessResult<IReadOnlyList<FileSystemEntry>> entriesResult =
            await fs.EnumerateFileSystemEntriesAsync(path!, null, options, cancellationToken);

        if (entriesResult.Outcome != FSAccessOutcome.Succeeded)
            return ToolResult.Fail(entriesResult.Message);

        IReadOnlyList<FileSystemEntry> entries = entriesResult.Value ?? [];
        List<FileSystemEntry> matches = new();

        foreach (FileSystemEntry entry in entries)
        {
            if (matches.Count >= _maxSearchResults)
                break;

            if (MatchesFilter(entry, query!, extensionFilter))
                matches.Add(entry);
        }

        bool limitReached = matches.Count >= _maxSearchResults;
        return ToolResult.Success(FormatResults(matches, limitReached, _maxSearchResults));
    }

    private static HashSet<string> NormalizeExtensions(string? extensions)
    {
        HashSet<string> normalized = new(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(extensions))
            return normalized;

        foreach (string token in extensions.Split(','))
        {
            string trimmed = token.Trim().TrimStart('.', '*').Trim().ToLowerInvariant();
            if (trimmed.Length > 0)
                normalized.Add(trimmed);
        }

        return normalized;
    }

    private static bool MatchesFilter(FileSystemEntry entry, string query, HashSet<string> extensions)
    {
        if (!entry.Name.Contains(query, StringComparison.Ordinal))
            return false;

        if (extensions.Count == 0)
            return true;

        if (entry.Kind == FileSystemEntryKind.Directory)
            return false;

        string extension = Path.GetExtension(entry.Name).TrimStart('.').ToLowerInvariant();
        return extensions.Contains(extension);
    }

    private static string FormatResults(IReadOnlyList<FileSystemEntry> entries, bool limitReached, int limit)
    {
        if (entries.Count == 0)
            return "No matches found.";

        StringBuilder builder = new();
        for (int i = 0; i < entries.Count; i++)
        {
            FileSystemEntry entry = entries[i];
            string line = entry.Kind == FileSystemEntryKind.Directory ? entry.Path + "/" : entry.Path;
            if (i > 0)
                builder.Append('\n');
            builder.Append(line);
        }

        if (limitReached)
            builder.Append($"\nResults limit of {limit} entries reached. Use a more specific query or narrower path to find additional matches.");

        return builder.ToString();
    }
}
