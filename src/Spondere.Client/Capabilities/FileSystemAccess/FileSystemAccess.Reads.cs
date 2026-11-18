using Spondere.Abstractions.Capabilities.Interfaces;
using Spondere.Client.Gate;
using static Spondere.Client.Capabilities.FileSystemAccessHelpers;

namespace Spondere.Client.Capabilities;

// Single-path read-only verbs: check, then read or stat or test.
internal sealed partial class FileSystemAccess
{
    /// <inheritdoc/>
    public async Task<FSAccessResult<ReadOnlyMemory<byte>>> ReadAsync(
        string path, long offset = -1, long length = -1, CancellationToken cancellationToken = default)
    {
        GatePathCheckOutcome check = _envelope.Check(path, PathAccessLevel.Read);
        if (check != GatePathCheckOutcome.Permitted)
            return MapCheckOutcomeToResult<ReadOnlyMemory<byte>>(check);

        if (!File.Exists(path))
            return Absent<ReadOnlyMemory<byte>>();

        if (length < 0 && offset < 0)
        {
            byte[] whole = await File.ReadAllBytesAsync(path, cancellationToken);
            return Succeeded<ReadOnlyMemory<byte>>(whole);
        }

        offset = Math.Min(offset, 0);

        await using FileStream file = new(
            path, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize: 1, FileOptions.Asynchronous | FileOptions.SequentialScan);

        if (offset > file.Length)
            return Succeeded(ReadOnlyMemory<byte>.Empty);

        file.Seek(offset, SeekOrigin.Begin);

        long count = length < 0 ? file.Length - offset : Math.Min(length, file.Length - offset);
        byte[] content = new byte[count];

        await file.ReadExactlyAsync(content, cancellationToken);
        return Succeeded<ReadOnlyMemory<byte>>(content);
    }

    /// <inheritdoc/>
    public Task<FSAccessResult<FileSystemStatResult>> StatAsync(string path, CancellationToken cancellationToken = default)
    {
        GatePathCheckOutcome check = _envelope.Check(path, PathAccessLevel.Read);
        if (check != GatePathCheckOutcome.Permitted)
            return Task.FromResult(MapCheckOutcomeToResult<FileSystemStatResult>(check));

        FileSystemStatResult? stat = GetStat(path);
        return Task.FromResult(stat is null
            ? Absent<FileSystemStatResult>()
            : Succeeded(stat));
    }

    /// <inheritdoc/>
    public Task<FSAccessResult<bool>> ExistsAsync(string path, CancellationToken cancellationToken = default)
    {
        GatePathCheckOutcome check = _envelope.Check(path, PathAccessLevel.Read);
        if (check != GatePathCheckOutcome.Permitted)
            return Task.FromResult(MapCheckOutcomeToResult<bool>(check));

        bool exists = File.Exists(path) || Directory.Exists(path);
        return Task.FromResult(exists
            ? Succeeded(true)
            : Absent<bool>());
    }
}
