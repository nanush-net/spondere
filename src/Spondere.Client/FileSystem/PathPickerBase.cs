namespace Spondere.Client.FileSystem;

/// <summary>Base for a picker that presents one dialog at a time.</summary>
/// <remarks>
/// The single-dialog rule is shared rather than repeated per platform, because two dialogs stacked on one machine is
/// the same defect whichever one opened first. Keeping it here means a platform implementation owns only its own
/// dialog.
/// <para>
/// Path canonicalization is here for the same reason. Whatever form a platform prints - a POSIX path, a converted
/// HFS path, or a Windows path with a trailing separator - it reaches the policy store in the one form the gate
/// resolves against.
/// </para>
/// </remarks>
public abstract class PathPickerBase : IPathPicker
{
    private readonly SemaphoreSlim _gate = new(1, 1);

    /// <summary>Presents the dialog, or reports that one is already open.</summary>
    /// <param name="request">What to select and how to present the dialog.</param>
    /// <param name="cancellationToken">Cancels the wait for the user's answer.</param>
    /// <returns>The outcome. Never null.</returns>
    public async Task<PathPickResult> PickAsync(PathPickRequest request, CancellationToken cancellationToken)
    {
        if (!await _gate.WaitAsync(0, cancellationToken))
            return PathPickResult.Busy();

        try
        {
            return await PresentAsync(request, cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Presents this platform's dialog.</summary>
    /// <param name="request">What to select and how to present the dialog.</param>
    /// <param name="cancellationToken">Cancels the wait for the user's answer.</param>
    /// <returns>The outcome. Never null.</returns>
    protected abstract Task<PathPickResult> PresentAsync(
        PathPickRequest request,
        CancellationToken cancellationToken);

    /// <summary>Reports chosen locations, canonicalized individually.</summary>
    /// <remarks>
    /// A pick is all-or-nothing: if any raw entry cannot be canonicalized, the whole pick fails with the
    /// offending entry's reason and no paths are returned.
    /// </remarks>
    /// <param name="rawPaths">The locations exactly as the platform printed them, in dialog order.</param>
    /// <returns>The outcome. Never null.</returns>
    protected static PathPickResult CanonicalPickMany(IReadOnlyList<string> rawPaths)
    {
        if (rawPaths.Count == 0)
            return PathPickResult.Failed("The dialog returned no location. Try again, or type the path by hand.");

        List<string> paths = new(rawPaths.Count);

        foreach (string raw in rawPaths)
        {
            if (!TryCanonicalize(raw, out string path, out string? reason))
                return PathPickResult.Failed(reason!);

            paths.Add(path);
        }

        return PathPickResult.Picked(paths);
    }

    /// <summary>Splits a platform dialog's line-separated output into raw paths.</summary>
    /// <param name="output">The dialog's standard output.</param>
    /// <returns>The non-empty, trimmed lines, in printed order.</returns>
    protected static IReadOnlyList<string> SplitLines(string output)
    {
        List<string> lines = [];

        foreach (string line in output.Split('\n'))
        {
            string trimmed = line.Trim();

            if (trimmed.Length > 0)
                lines.Add(trimmed);
        }

        return lines;
    }

    /// <summary>Canonicalizes one raw path, or reports why it cannot be.</summary>
    /// <param name="rawPath">The location exactly as the platform printed it.</param>
    /// <param name="path">The canonical absolute path, when the raw path is usable.</param>
    /// <param name="reason">Why the path is unusable, when it is not.</param>
    /// <returns>True when <paramref name="path"/> was produced.</returns>
    private static bool TryCanonicalize(string rawPath, out string path, out string? reason)
    {
        string trimmed = rawPath.Trim();

        if (trimmed.Length == 0)
        {
            path = string.Empty;
            reason = "The dialog returned an empty location. Try again, or type the path by hand.";
            return false;
        }

        // A folder path that a platform prints with a trailing separator is the same folder. No platform documents
        // whether it adds one, so it is normalized here rather than assumed either way - except at a root, where the
        // separator is the whole path.
        if (trimmed.Length > 1 && IsTrailingSeparator(trimmed))
            trimmed = trimmed[..^1];

        try
        {
            path = Path.GetFullPath(trimmed);
            reason = null;
            return true;
        }
        catch (Exception failure) when (failure is ArgumentException or NotSupportedException or PathTooLongException)
        {
            path = string.Empty;
            reason = $"The dialog returned '{trimmed}', which is not a usable path. Try again, or type the path by hand.";
            return false;
        }
    }

    /// <summary>Reports whether a path ends in a directory separator.</summary>
    /// <param name="path">The path to inspect.</param>
    /// <returns>True when the last character separates directories on this platform.</returns>
    private static bool IsTrailingSeparator(string path)
    {
        char last = path[^1];

        return last == Path.DirectorySeparatorChar || last == Path.AltDirectorySeparatorChar;
    }
}
