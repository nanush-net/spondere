namespace Spondere.Client.FileSystem;

/// <summary>How a request to the system's location dialog ended.</summary>
public enum PathPickStatus
{
    /// <summary>The user chose one or more locations. <see cref="PathPickResult.Paths"/> carries them.</summary>
    Picked,

    /// <summary>The user dismissed the dialog. Nothing was chosen, and nothing went wrong.</summary>
    Cancelled,

    /// <summary>This machine cannot present the dialog, so the caller should fall back.</summary>
    /// <remarks>
    /// A machine with no desktop session - headless, a container, or a remote shell - has no dialog to open. That is
    /// an expected outcome rather than a failure, which is why it is a status and not an exception.
    /// </remarks>
    Unavailable,

    /// <summary>A dialog is already open. The caller should not stack a second one.</summary>
    Busy,

    /// <summary>The dialog was opened and did not produce a location. <see cref="PathPickResult.Reason"/> says why.</summary>
    Failed
}

/// <summary>The outcome of one request to the operating system's location dialog.</summary>
/// <remarks>
/// Every outcome the picker can produce is one of these, so a caller never has to catch an exception to learn that a
/// dialog could not open. <see cref="Reason"/> is set for the two outcomes a user may need to act on, and it says
/// what to do next in the same sentence that says what happened.
/// <para>
/// A pick is all-or-nothing: <see cref="Paths"/> carries every chosen location, in dialog order, or the pick failed
/// as a whole. There is no partial answer.
/// </para>
/// </remarks>
public sealed record PathPickResult
{
    /// <summary>How the request ended.</summary>
    public PathPickStatus Status { get; }

    /// <summary>The chosen locations as canonical absolute paths, or empty when nothing was chosen. Never null.</summary>
    public IReadOnlyList<string> Paths { get; }

    /// <summary>Why the request ended this way, or null when no explanation is needed.</summary>
    public string? Reason { get; }

    /// <summary>Creates a pick outcome.</summary>
    /// <param name="status">How the request ended.</param>
    /// <param name="paths">The chosen locations, or empty when nothing was chosen.</param>
    /// <param name="reason">Why the request ended this way, or null when no explanation is needed.</param>
    private PathPickResult(PathPickStatus status, IReadOnlyList<string> paths, string? reason)
    {
        Status = status;
        Paths = paths;
        Reason = reason;
    }

    /// <summary>Reports chosen locations.</summary>
    /// <param name="paths">The chosen locations, as canonical absolute paths, in dialog order. Must not be empty.</param>
    /// <returns>The outcome. Never null.</returns>
    public static PathPickResult Picked(IReadOnlyList<string> paths) => new(PathPickStatus.Picked, paths, null);

    /// <summary>Reports a dismissed dialog.</summary>
    /// <returns>The outcome. Never null.</returns>
    public static PathPickResult Cancelled() => new(PathPickStatus.Cancelled, [], null);

    /// <summary>Reports that this machine has no dialog to present.</summary>
    /// <param name="reason">What is missing and what the caller should do instead.</param>
    /// <returns>The outcome. Never null.</returns>
    public static PathPickResult Unavailable(string reason) => new(PathPickStatus.Unavailable, [], reason);

    /// <summary>Reports that a dialog is already open.</summary>
    /// <returns>The outcome. Never null.</returns>
    public static PathPickResult Busy() => new(PathPickStatus.Busy, [], null);

    /// <summary>Reports a dialog that opened and produced nothing.</summary>
    /// <param name="reason">What went wrong and what to do next.</param>
    /// <returns>The outcome. Never null.</returns>
    public static PathPickResult Failed(string reason) => new(PathPickStatus.Failed, [], reason);
}
