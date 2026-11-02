namespace Spondere.Client.FileSystem;

/// <summary>Asks the operating system for a location, using its own dialog.</summary>
/// <remarks>
/// The dialog is the one part of location selection that differs per platform, which is why this seam exists. The
/// browser cannot answer the question: a file input reports a path relative to the folder the user picked, and a
/// directory handle reports no path at all, so neither can produce the absolute path the gate resolves against. The
/// client process owns this machine's filesystem, so the answer has to come from here.
/// <para>
/// There are four implementations, one per supported platform plus one for a machine with no dialog. The composition
/// root picks by platform, and no caller knows which one it holds.
/// </para>
/// </remarks>
public interface IPathPicker
{
    /// <summary>Presents the operating system's location dialog and reports what the user chose.</summary>
    /// <remarks>
    /// This never throws for an outcome the user can produce. A dismissed dialog is
    /// <see cref="PathPickStatus.Cancelled"/> and a machine with no dialog is
    /// <see cref="PathPickStatus.Unavailable"/>, and both are returned as data.
    /// </remarks>
    /// <param name="request">What to select and how to present the dialog.</param>
    /// <param name="cancellationToken">Cancels the wait for the user's answer.</param>
    /// <returns>The outcome. Never null.</returns>
    Task<PathPickResult> PickAsync(PathPickRequest request, CancellationToken cancellationToken);
}
