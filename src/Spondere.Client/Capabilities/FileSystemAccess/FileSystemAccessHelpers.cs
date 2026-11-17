using Spondere.Abstractions.Capabilities.Interfaces;
using Spondere.Client.Gate;

namespace Spondere.Client.Capabilities;

// Shared statics: the dual-to-single action translation, the check-to-result mapping, the result builders, and the
// stat utilities every concern uses.
internal static class FileSystemAccessHelpers
{
    /// <summary>The single actions each dual-path action translates into, source side then destination side.</summary>
    /// <remarks>
    /// A move deletes the source and writes the destination. A copy reads the source and writes the destination. An
    /// archive reads the source, which stays in place, and writes the destination. The envelope's check takes one
    /// action, so this table is the only place a dual-path action becomes two single actions.
    /// </remarks>
    private static readonly IReadOnlyDictionary<GatePathAction, (GatePathAction Source, GatePathAction Destination)>
        DualActionTranslation = new Dictionary<GatePathAction, (GatePathAction Source, GatePathAction Destination)>
        {
            { GatePathAction.Copy, (GatePathAction.Read, GatePathAction.Write) },
            { GatePathAction.Move, (GatePathAction.Delete, GatePathAction.Write) },
            { GatePathAction.Archive, (GatePathAction.Read, GatePathAction.Write) },
        };

    /// <summary>Translates a dual-path action into the single action each touched side is checked with.</summary>
    /// <param name="gatePathAction">The dual-path action the transfer performs.</param>
    /// <returns>The source side's action and the destination side's action.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="gatePathAction"/> is not a dual-path action.</exception>
    internal static (GatePathAction Source, GatePathAction Destination) Translate(GatePathAction gatePathAction)
        => DualActionTranslation.TryGetValue(gatePathAction, out (GatePathAction Source, GatePathAction Destination) actions)
            ? actions
            : throw new ArgumentOutOfRangeException(
                nameof(gatePathAction),
                gatePathAction,
                "Only a dual-path action translates into two single actions.");

    /// <summary>Checks a move, copy, or archive's touched paths; null when the transfer may proceed.</summary>
    /// <remarks>
    /// The transfer action is translated into its two single actions, and each side is checked with its own: the
    /// source at the source action and the destination at the destination action. A hidden denial is refused as
    /// absence; a user-policy denial is refused with its reason.
    /// </remarks>
    /// <param name="envelope">The envelope to check against.</param>
    /// <param name="sourcePath">The path being transferred.</param>
    /// <param name="destinationPath">The path the transfer produces.</param>
    /// <param name="gatePathAction">The dual-path action the transfer performs.</param>
    /// <returns>The refusal result when a touched path is absent or denied; null when the transfer may proceed.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="gatePathAction"/> is not a dual-path action.</exception>
    internal static FileSystemTransferResult? TransferCheck(
        GatePathEnvelope envelope, string sourcePath, string destinationPath, GatePathAction gatePathAction)
    {
        (GatePathAction sourceAction, GatePathAction destinationAction) = Translate(gatePathAction);

        GatePathCheckOutcome sourceCheck = envelope.Check(sourcePath, sourceAction);

        if (sourceCheck == GatePathCheckOutcome.Hidden)
            return AbsentTransfer($"Source path '{sourcePath}' does not exist.");

        if (sourceCheck == GatePathCheckOutcome.DeniedByUserPolicy)
            return DeniedTransfer($"Source path '{sourcePath}' was denied by the user's policy.");

        GatePathCheckOutcome destinationCheck = envelope.Check(destinationPath, destinationAction);

        if (destinationCheck == GatePathCheckOutcome.Hidden)
            return AbsentTransfer($"Destination path '{destinationPath}' does not exist.");

        if (destinationCheck == GatePathCheckOutcome.DeniedByUserPolicy)
            return DeniedTransfer($"Destination path '{destinationPath}' was denied by the user's policy.");

        string? destinationDirectory = Path.GetDirectoryName(destinationPath);
        if (string.IsNullOrEmpty(destinationDirectory) || !Directory.Exists(destinationDirectory))
            return AbsentTransfer($"Destination directory '{destinationDirectory}' does not exist.");

        return null;
    }

    /// <summary>Maps a check outcome onto the public access-result axis.</summary>
    /// <remarks>A hidden denial collapses to absence; a user-policy denial becomes DeniedByPolicy.</remarks>
    /// <typeparam name="T">The payload's type.</typeparam>
    /// <param name="check">The envelope's check outcome.</param>
    /// <returns>The matching result. Never null.</returns>
    internal static FSAccessResult<T> MapCheckOutcomeToResult<T>(GatePathCheckOutcome check) => check switch
    {
        GatePathCheckOutcome.DeniedByUserPolicy => new FSAccessResult<T>
        {
            Outcome = FSAccessOutcome.DeniedByPolicy,
            SkippedByPolicy = 0,
            Value = default,
        },
        GatePathCheckOutcome.Hidden => new FSAccessResult<T>
        {
            Outcome = FSAccessOutcome.Absent,
            SkippedByPolicy = 0,
            Value = default,
        },
        _ => throw new InvalidOperationException(
            $"A permitted check reached the denial mapper; every caller must test for GatePathCheckOutcome.Permitted before mapping."),
    };

    /// <summary>Maps a check outcome onto the public access-result axis.</summary>
    /// <param name="check">The envelope's check outcome.</param>
    /// <returns>The matching result. Never null.</returns>
    internal static FSAccessResult MapCheckOutcomeToResult(GatePathCheckOutcome check) => check switch
    {
        GatePathCheckOutcome.DeniedByUserPolicy => new FSAccessResult
        {
            Outcome = FSAccessOutcome.DeniedByPolicy,
            SkippedByPolicy = 0,
        },
        GatePathCheckOutcome.Hidden => new FSAccessResult
        {
            Outcome = FSAccessOutcome.Absent,
            SkippedByPolicy = 0,
        },
        _ => throw new InvalidOperationException(
            $"A permitted check reached the denial mapper; every caller must test for GatePathCheckOutcome.Permitted before mapping."),
    };

    /// <summary>Maps a check outcome onto the public access-result axis.</summary>
    /// <remarks>The hidden refusal carries the absent message, so a hidden path is indistinguishable from an absent one.</remarks>
    /// <param name="check">The envelope's check outcome.</param>
    /// <param name="absentMessage">The message for an absent or hidden path, for the transfer Message channel.</param>
    /// <param name="deniedMessage">The message for a user-policy denial, for the transfer Message channel.</param>
    /// <returns>The matching transfer result. Never null.</returns>
    internal static FileSystemTransferResult MapCheckOutcomeToResult(GatePathCheckOutcome check, string absentMessage, string deniedMessage) => check switch
    {
        GatePathCheckOutcome.DeniedByUserPolicy => new FileSystemTransferResult
        {
            Outcome = FSAccessOutcome.DeniedByPolicy,
            SkippedByPolicy = 0,
            Message = deniedMessage,
        },
        GatePathCheckOutcome.Hidden => new FileSystemTransferResult
        {
            Outcome = FSAccessOutcome.Absent,
            SkippedByPolicy = 0,
            Message = absentMessage,
        },
        _ => throw new InvalidOperationException(
            $"A permitted check reached the denial mapper; every caller must test for GatePathCheckOutcome.Permitted before mapping."),
    };

    /// <summary>Builds the result of a successful operation.</summary>
    /// <typeparam name="T">The payload's type.</typeparam>
    /// <param name="value">The operation's payload.</param>
    /// <returns>The result. Never null.</returns>
    internal static FSAccessResult<T> Succeeded<T>(T value) => new()
    {
        Outcome = FSAccessOutcome.Succeeded,
        SkippedByPolicy = 0,
        Value = value,
    };

    /// <summary>Builds the result of an absent path.</summary>
    /// <typeparam name="T">The payload's type.</typeparam>
    /// <returns>The result. Never null.</returns>
    internal static FSAccessResult<T> Absent<T>() => new()
    {
        Outcome = FSAccessOutcome.Absent,
        SkippedByPolicy = 0,
        Value = default,
    };

    /// <summary>Builds the result of a completed transfer.</summary>
    /// <param name="skipped">How many paths the user's policy skipped.</param>
    /// <returns>The success result. Never null.</returns>
    internal static FileSystemTransferResult Transferred(int skipped = 0) => new()
    {
        Outcome = FSAccessOutcome.Succeeded,
        SkippedByPolicy = skipped,
        Message = string.Empty,
    };

    /// <summary>Builds the result of a refused transfer: the path does not exist.</summary>
    /// <param name="message">What failed and why.</param>
    /// <returns>The failure result. Never null.</returns>
    internal static FileSystemTransferResult AbsentTransfer(string message) => new()
    {
        Outcome = FSAccessOutcome.Absent,
        SkippedByPolicy = 0,
        Message = message,
    };

    /// <summary>Builds the result of a refused transfer: the user's policy denied the touch.</summary>
    /// <param name="message">What failed and why.</param>
    /// <returns>The failure result. Never null.</returns>
    internal static FileSystemTransferResult DeniedTransfer(string message) => new()
    {
        Outcome = FSAccessOutcome.DeniedByPolicy,
        SkippedByPolicy = 0,
        Message = message,
    };

    /// <summary>Builds the result of a refused transfer: the request cannot be served as asked.</summary>
    /// <remarks>The path exists and the permission stands; the shape of the request is what failed.</remarks>
    /// <param name="message">What failed and why.</param>
    /// <returns>The failure result. Never null.</returns>
    internal static FileSystemTransferResult TransferFailed(string message) => new()
    {
        Outcome = FSAccessOutcome.Absent,
        SkippedByPolicy = 0,
        Message = message,
    };

    /// <summary>Reads a path's metadata without IO policy - the caller has already checked the touch.</summary>
    /// <param name="path">The checked path to stat.</param>
    /// <returns>The metadata, or null when the path does not exist.</returns>
    internal static FileSystemStatResult? GetStat(string path)
    {
        FileSystemEntryKind kind;
        FileSystemInfo info;

        if (Directory.Exists(path))
        {
            kind = FileSystemEntryKind.Directory;
            info = new DirectoryInfo(path);
        }
        else if (File.Exists(path))
        {
            kind = FileSystemEntryKind.File;
            info = new FileInfo(path);
        }
        else
        {
            return null;
        }

        return new FileSystemStatResult
        {
            Kind = kind,
            Size = info is FileInfo file ? file.Length : 0,
            CreatedAt = info.CreationTimeUtc,
            ModifiedAt = info.LastWriteTimeUtc,
            Attributes = info.Attributes,
        };
    }

    /// <summary>Builds a listed entry from a checked path and its stat.</summary>
    /// <param name="entryPath">The checked path.</param>
    /// <param name="stat">The path's stat.</param>
    /// <returns>The entry. Never null.</returns>
    internal static FileSystemEntry EntryFromStat(string entryPath, FileSystemStatResult stat) => new()
    {
        Path = entryPath,
        Name = Path.GetFileName(entryPath),
        Kind = stat.Kind,
        Size = stat.Size,
        CreatedAt = stat.CreatedAt,
        ModifiedAt = stat.ModifiedAt,
        Attributes = stat.Attributes,
    };
}
