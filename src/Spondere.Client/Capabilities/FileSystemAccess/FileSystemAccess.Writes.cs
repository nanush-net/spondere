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
            return Absent();

        if (append)
        {
            await using FileStream appendStream = new(
                path, FileMode.Append, FileAccess.Write, FileShare.None);
            await appendStream.WriteAsync(content, cancellationToken);
            return Succeeded();
        }

        return await WriteAtomicallyAsync(path, content, cancellationToken);
    }

    /// <summary>Writes content to a path via a temp file and atomic rename, replacing any existing file.</summary>
    // The temp file is an internal implementation detail of an authorized write: the envelope already
    // authorized replacing the target, so the temp file - created, written, renamed, or cleaned up in the
    // same directory - is covered by that same authorization. The gate is deliberately not consulted for
    // the temp path; a file-specific grant on the target does not extend to sibling temp files, and
    // requiring it would deny writes the envelope authorized.
    private async Task<FSAccessResult> WriteAtomicallyAsync(
        string path, ReadOnlyMemory<byte> content, CancellationToken cancellationToken)
    {
        string tempPath = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            await using (FileStream temp = new(
                tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.Asynchronous))
            {
                await temp.WriteAsync(content, cancellationToken);
                await temp.FlushAsync(cancellationToken);
            }

            File.Move(tempPath, path, overwrite: true);
            return Succeeded();
        }
        catch (Exception ex)
        {
            try
            {
                if (File.Exists(tempPath))
                    File.Delete(tempPath);
            }
            catch
            {
                // Best effort: a leftover temp file is litter, not data loss, and must not mask the failure.
            }

            return new FSAccessResult
            {
                Outcome = FSAccessOutcome.Absent,
                SkippedByPolicy = 0,
                Message = $"write to '{path}' failed: {ex.Message}",
            };
        }
    }

    /// <inheritdoc/>
    public async Task<FSAccessResult> CreateDirectoryAsync(string path, CancellationToken cancellationToken = default)
    {
        GatePathCheckOutcome check = _envelope.Check(path, PathAccessLevel.Write);
        if (check != GatePathCheckOutcome.Permitted)
            return MapCheckOutcomeToResult(check);

        if (Directory.Exists(path))
            return Succeeded();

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
        return Succeeded();
    }
}
