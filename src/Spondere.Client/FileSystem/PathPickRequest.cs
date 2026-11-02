namespace Spondere.Client.FileSystem;

/// <summary>One request to the operating system's own location dialog.</summary>
/// <remarks>
/// This carries what a dialog needs to present itself, and nothing about what the answer will be used for. Whether
/// the chosen location becomes a path rule or a knowledge base binding is the calling surface's business.
/// </remarks>
public sealed record PathPickRequest
{
    /// <summary>The dialog's caption.</summary>
    public string Title { get; }

    /// <summary>The directory the dialog opens at, or null to let the platform choose.</summary>
    /// <value>Null when the caller has no starting point. A path that no longer exists is ignored by the picker.</value>
    public string? StartPath { get; }

    /// <summary>Creates a pick request.</summary>
    /// <param name="title">The dialog's caption.</param>
    /// <param name="startPath">The directory the dialog opens at, or null to let the platform choose.</param>
    public PathPickRequest(string title, string? startPath)
    {
        Title = title;
        StartPath = startPath;
    }
}
