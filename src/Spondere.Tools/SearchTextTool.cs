using System.Text;
using Spondere.Abstractions.Capabilities;
using Spondere.Abstractions.Capabilities.Interfaces;
using Spondere.Abstractions.Infrastructure;
using Spondere.Abstractions.Tools;

namespace Spondere.Tools;

/// <summary>Searches file contents for lines containing a literal substring.</summary>
public class SearchTextTool : ITool
{
    private readonly int _maxSearchResults;
    private readonly int _maxMatchesPerFile;
    private readonly int _searchMatchWindow;

    /// <summary>Creates the tool.</summary>
    /// <param name="maxSearchResults">The maximum number of matches to return across all files.</param>
    /// <param name="maxMatchesPerFile">The maximum number of matches to return per file.</param>
    /// <param name="searchMatchWindow">The number of characters to show on each side of a match.</param>
    public SearchTextTool(int maxSearchResults, int maxMatchesPerFile, int searchMatchWindow)
    {
        _maxSearchResults = maxSearchResults;
        _maxMatchesPerFile = maxMatchesPerFile;
        _searchMatchWindow = searchMatchWindow;
    }

    public ToolDescriptor Descriptor { get; } = new (
        ToolName: "search_text",
        DisplayName: "Search Text",
        Description: "Search file contents for lines containing a literal substring",
        Parameters:
        [
            new ToolParameterDeclaration("path", "The root directory to search under", typeof(string).FullName!, true, ResourceTypes.Path, "read"),
            new ToolParameterDeclaration("query", "The literal substring to match in file lines", typeof(string).FullName!, true),
            new ToolParameterDeclaration("extensions", "Comma-separated file extensions to include, e.g. \"cs,ts,md\". Leading dots and asterisks are ignored. Omit to search all file types", typeof(string).FullName!, false),
            new ToolParameterDeclaration("case_sensitive", "Whether the match is case-sensitive. Defaults to false", typeof(bool).FullName!, false)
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
            .GetOptional("extensions", out string? extensions)
            .GetOptional("case_sensitive", out bool? caseSensitive);

        if (reader.HasFailures)
            return ToolResult.Fail(reader.FailureReasons);

        if (query!.Length == 0)
            return ToolResult.Fail("query must not be empty");

        if (!toolContext.TryGetCapability(out IFileSystemAccess? fsAccess))
            return ToolResult.Fail("could not get the FileSystemAccess capability");

        IFileSystemAccess fs = fsAccess!;
        HashSet<string> extensionFilter = NormalizeExtensions(extensions);

        FSAccessResult<FileSystemStatResult> statResult = await fs.StatAsync(path!, cancellationToken);
        if (statResult.Outcome != FSAccessOutcome.Succeeded)
            return ToolResult.Fail(statResult.Message);

        if (statResult.Value!.Kind == FileSystemEntryKind.File)
        {
            FileSearchResult singleResult = await SearchFileAsync(
                fs, path!, query!, caseSensitive == true, _maxSearchResults, _searchMatchWindow, cancellationToken);

            if (singleResult.ReadFailed)
                return ToolResult.Fail("could not read the file");

            List<FileSearchResult> singleResults = singleResult.Entries.Count > 0 ? [singleResult] : [];
            bool singleLimitReached = singleResult.TotalMatchesInFile > _maxSearchResults;
            return ToolResult.Success(FormatResults(singleResults, singleLimitReached, _maxSearchResults, 0));
        }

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
        List<FileSearchResult> results = new();
        int totalEntries = 0;
        int skippedFiles = 0;
        bool limitReached = false;

        foreach (FileSystemEntry entry in entries)
        {
            if (totalEntries >= _maxSearchResults)
            {
                limitReached = true;
                break;
            }

            if (entry.Kind == FileSystemEntryKind.Directory)
                continue;

            if (!PassesExtensionFilter(entry, extensionFilter))
                continue;

            int remaining = _maxSearchResults - totalEntries;
            int cap = Math.Min(_maxMatchesPerFile, remaining);
            FileSearchResult fileResult = await SearchFileAsync(
                fs, entry.Path, query, caseSensitive == true, cap, _searchMatchWindow, cancellationToken);

            if (fileResult.ReadFailed)
            {
                skippedFiles++;
                continue;
            }

            if (fileResult.Entries.Count == 0)
                continue;

            results.Add(fileResult);
            totalEntries += fileResult.Entries.Count;
        }

        if (totalEntries >= _maxSearchResults)
            limitReached = true;

        return ToolResult.Success(FormatResults(results, limitReached, _maxSearchResults, skippedFiles));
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

    private static bool PassesExtensionFilter(FileSystemEntry entry, HashSet<string> extensions)
    {
        if (extensions.Count == 0)
            return true;

        string extension = Path.GetExtension(entry.Name).TrimStart('.').ToLowerInvariant();
        return extensions.Contains(extension);
    }

    private static async Task<FileSearchResult> SearchFileAsync(
        IFileSystemAccess fs,
        string filePath,
        string query,
        bool caseSensitive,
        int maxMatches,
        int window,
        CancellationToken cancellationToken)
    {
        FileSearchResult result = new() { Path = filePath };
        StringComparison comparison = caseSensitive ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;

        FSAccessResult<ReadOnlyMemory<byte>> readResult = await fs.ReadAsync(filePath, -1, -1, cancellationToken);
        if (readResult.Outcome != FSAccessOutcome.Succeeded)
        {
            result.ReadFailed = true;
            return result;
        }

        if (!TextFileDecoder.TryDecodeTextFile(readResult.Value, out string text, out _))
            return result;

        string[] lines = ToolsHelpers.SplitLines(text);
        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i];
            if (!line.Contains(query, comparison))
                continue;

            result.TotalMatchesInFile++;

            if (result.Entries.Count < maxMatches)
                result.Entries.Add(FormatMatchLine(line, i + 1, query, comparison, window));
        }

        result.Truncated = result.TotalMatchesInFile > result.Entries.Count;
        return result;
    }

    private static int CountOccurrences(string line, string query, StringComparison comparison)
    {
        if (query.Length == 0)
            return 0;

        int count = 0;
        int index = 0;
        while ((index = line.IndexOf(query, index, comparison)) >= 0)
        {
            count++;
            index += query.Length;
        }

        return count;
    }

    private static string FormatMatchLine(string line, int lineNumber, string query, StringComparison comparison, int window)
    {
        int matchIndex = line.IndexOf(query, comparison);
        int start = Math.Max(0, matchIndex - window);
        int end = Math.Min(line.Length, matchIndex + query.Length + window);

        string snippet = line[start..end];
        if (start > 0)
            snippet = "..." + snippet;
        if (end < line.Length)
            snippet += "...";

        int occurrences = CountOccurrences(line, query, comparison);
        string suffix = occurrences > 1 ? $" ({occurrences} matches on this line)" : string.Empty;

        return $"  {lineNumber}: {snippet}{suffix}";
    }

    private static string FormatResults(IReadOnlyList<FileSearchResult> results, bool limitReached, int limit, int skippedFiles)
    {
        if (results.Count == 0)
        {
            return skippedFiles > 0
                ? $"No matches found.\n({skippedFiles} files skipped: unreadable or denied)"
                : "No matches found.";
        }

        StringBuilder builder = new();
        for (int i = 0; i < results.Count; i++)
        {
            FileSearchResult result = results[i];
            if (i > 0)
                builder.Append('\n');

            builder.Append(result.Path);
            foreach (string entry in result.Entries)
                builder.Append('\n').Append(entry);

            if (result.Truncated)
                builder.Append($"\n  (file truncated, {result.TotalMatchesInFile} total matches)");
        }

        if (skippedFiles > 0)
            builder.Append($"\n({skippedFiles} files skipped: unreadable or denied)");

        if (limitReached)
            builder.Append($"\nResults limit of {limit} entries reached. Use a more specific query or narrower path to find additional matches.");

        return builder.ToString();
    }

    /// <summary>The per-file outcome of a content search.</summary>
    private sealed class FileSearchResult
    {
        /// <summary>The file's path.</summary>
        public required string Path { get; init; }

        /// <summary>The formatted match entries, capped at the per-file limit.</summary>
        public List<string> Entries { get; } = new();

        /// <summary>The number of matching lines in the file, including those beyond the per-file cap.</summary>
        public int TotalMatchesInFile { get; set; }

        /// <summary>Whether the read of the file failed (absent or denied), as opposed to no matches being found.</summary>
        public bool ReadFailed { get; set; }

        /// <summary>Whether the file had more matching lines than were shown.</summary>
        public bool Truncated { get; set; }
    }
}
