using System.Text;
using Spondere.Abstractions.Capabilities;
using Spondere.Abstractions.Capabilities.Interfaces;
using Spondere.Abstractions.Infrastructure;
using Spondere.Abstractions.Tools;

namespace Spondere.Tools;

public class ListPathTool : ITool
{
    private const int MaxDepth = 4;

    public ToolDescriptor Descriptor { get; } = new (
        ToolName: "list_path",
        DisplayName: "List Path",
        Description: "List a path: its stat info when it is a file, or its tree when it is a directory",
        Parameters:
        [
            new ToolParameterDeclaration("path", "The path to inspect. Omit to list the available root paths", typeof(string).FullName!, false, ResourceTypes.Path, "read"),
            new ToolParameterDeclaration("depth", "How many directory levels to descend. Defaults to 0. Clamped to 4. Ignored when path is a file", typeof(int).FullName!, false),
            new ToolParameterDeclaration("include_meta", "Whether to include size and timestamps per entry. Defaults to false. Ignored when path is a file (stat returned automatically)", typeof(bool).FullName!, false)
        ],
        Category: "Filesystem",
        Capabilities: Capability.Use<IFileSystemAccess>()
        );

    public async Task<ToolResult> ExecuteAsync(IToolContext toolContext, CancellationToken cancellationToken)
    {
        ToolParameterReader reader = new ToolParameterReader(toolContext.ParameterValues)
            .GetOptional("path", out string? path)
            .GetOptional("depth", out int? depth)
            .GetOptional("include_meta", out bool? includeMeta);

        if (reader.HasFailures)
            return ToolResult.Fail(reader.FailureReasons);

        if (!toolContext.TryGetCapability(out IFileSystemAccess? fsAccess))
            return ToolResult.Fail("could not get the FileSystemAccess capability");

        IFileSystemAccess fs = fsAccess!;
        int effectiveDepth = Math.Clamp(depth ?? 0, 0, MaxDepth);
        bool effectiveIncludeMeta = includeMeta ?? false;

        if (path is null)
            return await ListRootsAsync(fs, cancellationToken);

        FSAccessResult<FileSystemStatResult> statResult = await fs.StatAsync(path, cancellationToken);
        if (statResult.Outcome != FSAccessOutcome.Succeeded || statResult.Value is null)
            return ToolResult.Fail(statResult.Message);

        FileSystemStatResult stat = statResult.Value;

        if (stat.Kind == FileSystemEntryKind.File)
            return ToolResult.Success(FormatStat(path, stat));

        EnumerationOptions options = new()
        {
            RecurseSubdirectories = effectiveDepth > 0,
            MaxRecursionDepth = effectiveDepth,
        };

        FSAccessResult<IReadOnlyList<FileSystemEntry>> entriesResult =
            await fs.EnumerateFileSystemEntriesAsync(path, null, options, cancellationToken);

        if (entriesResult.Outcome != FSAccessOutcome.Succeeded)
            return ToolResult.Fail(entriesResult.Message);

        IReadOnlyList<FileSystemEntry> entries = entriesResult.Value ?? [];
        string tree = RenderTree(path, entries, effectiveIncludeMeta);

        if (entriesResult.SkippedByPolicy > 0)
            tree += $"\n({entriesResult.SkippedByPolicy} entr{(entriesResult.SkippedByPolicy == 1 ? "y" : "ies")} hidden by policy)";

        return ToolResult.Success(tree);
    }

    private static async Task<ToolResult> ListRootsAsync(IFileSystemAccess fsAccess, CancellationToken cancellationToken)
    {
        FSAccessResult<IReadOnlyList<string>> rootsResult = await fsAccess.ListRootsAsync(cancellationToken);
        if (rootsResult.Outcome != FSAccessOutcome.Succeeded)
            return ToolResult.Fail(rootsResult.Message);

        IReadOnlyList<string> roots = rootsResult.Value ?? [];
        return ToolResult.Success(roots.Count == 0 ? "(no root paths available)" : string.Join('\n', roots));
    }

    private static string FormatStat(string path, FileSystemStatResult stat) =>
        $"{path}\nkind: {stat.Kind}\nsize: {stat.Size} bytes\ncreated: {stat.CreatedAt:O}\nmodified: {stat.ModifiedAt:O}\nattributes: {stat.Attributes}";

    private static string RenderTree(string root, IReadOnlyList<FileSystemEntry> entries, bool includeMeta)
    {
        StringBuilder builder = new();
        builder.Append(root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)).Append('/');

        foreach (FileSystemEntry entry in entries.OrderBy(e => e.Path, StringComparer.Ordinal))
        {
            string relative = Path.GetRelativePath(root, entry.Path);
            int depth = relative.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).Length - 1;
            string indent = new string(' ', (depth + 1) * 2);
            string name = entry.Kind == FileSystemEntryKind.Directory ? entry.Name + "/" : entry.Name;

            builder.Append('\n').Append(indent).Append(name);

            if (includeMeta)
                builder.Append($"  (size: {entry.Size} bytes, created: {entry.CreatedAt:O}, modified: {entry.ModifiedAt:O})");
        }

        return builder.ToString();
    }
}
