using Spondere.Abstractions.Capabilities.Interfaces;
using Spondere.Client.Gate;
using static Spondere.Client.Capabilities.FileSystemAccessHelpers;

namespace Spondere.Client.Capabilities;

// Single-path mutations: check, then write or create, every missing parent checked first.
internal sealed partial class FileSystemAccess
{
    /// <inheritdoc/>
    public async Task<FSAccessResult> WriteAsync(
        string path, ReadOnlyMemory<byte> content, bool append = false, CancellationToken cancellationToken = default)
    {
        GatePathCheckOutcome check = _envelope.Check(path, PathAccessLevel.Write);
        if (check != GatePathCheckOutcome.Permitted)
            return MapCheckOutcomeToResult(check);

        string? directory = Path.GetDirectoryName(path);
        if (string.IsNullOrEmpty(directory) || !Directory.Exists(directory))
            return new FSAccessResult { Outcome = FSAccessOutcome.Absent, SkippedByPolicy = 0 };

        await using FileStream file = new(
            path, append ? FileMode.Append : FileMode.Create, FileAccess.Write, FileShare.None);
        await file.WriteAsync(content, cancellationToken);
        return new FSAccessResult { Outcome = FSAccessOutcome.Succeeded, SkippedByPolicy = 0 };
    }

    /// <inheritdoc/>
    public async Task<FSAccessResult> CreateDirectoryAsync(string path, CancellationToken cancellationToken = default)
    {
        GatePathCheckOutcome check = _envelope.Check(path, PathAccessLevel.Write);
        if (check != GatePathCheckOutcome.Permitted)
            return MapCheckOutcomeToResult(check);

        if (Directory.Exists(path))
            return new FSAccessResult { Outcome = FSAccessOutcome.Succeeded, SkippedByPolicy = 0 };

        List<string> missing = [];
        string? level = Path.GetDirectoryName(path);
        while (!string.IsNullOrEmpty(level) && !Directory.Exists(level))
        {
            missing.Add(level);
            level = Path.GetDirectoryName(level); // get the parent dir
        }

        foreach (string missingLevel in missing)
        {
            GatePathCheckOutcome levelCheck = _envelope.Check(missingLevel, PathAccessLevel.Write);
            if (levelCheck != GatePathCheckOutcome.Permitted)
                return MapCheckOutcomeToResult(levelCheck);
        }

        Directory.CreateDirectory(path);
        return new FSAccessResult { Outcome = FSAccessOutcome.Succeeded, SkippedByPolicy = 0 };
    }
}
