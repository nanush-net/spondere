namespace Spondere.Client.FileSystem;

/// <summary>What kind of location the dialog asks the user to choose.</summary>
public enum PickMode
{
    /// <summary>A directory.</summary>
    Folder,

    /// <summary>A file.</summary>
    File
}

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

    /// <summary>What kind of location the dialog asks the user to choose.</summary>
    public PickMode Mode { get; }

    /// <summary>Whether the user may choose more than one file.</summary>
    /// <remarks>Applies to <see cref="PickMode.File"/> only. Folder picks are always single.</remarks>
    public bool AllowMultiple { get; }

    /// <summary>Creates a pick request.</summary>
    /// <param name="title">The dialog's caption.</param>
    /// <param name="startPath">The directory the dialog opens at, or null to let the platform choose.</param>
    /// <param name="mode">What kind of location to choose. Defaults to <see cref="PickMode.Folder"/>.</param>
    /// <param name="allowMultiple">Whether the dialog allows choosing more than one file. Ignored for folder picks.</param>
    public PathPickRequest(string title, string? startPath, PickMode mode = PickMode.Folder, bool allowMultiple = false)
    {
        Title = title;
        StartPath = startPath;
        Mode = mode;
        AllowMultiple = allowMultiple;
    }
}
