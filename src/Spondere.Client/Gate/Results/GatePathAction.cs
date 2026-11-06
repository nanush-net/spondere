namespace Spondere.Client.Gate;

/// <summary>The verbs a path-touching capability call performs.</summary>
/// <remarks>Adding a verb is a core change: the verb, its access model, and its evaluator treatment land together.</remarks>
internal enum GatePathAction
{
    /// <summary>Reads a file's content.</summary>
    Read,

    /// <summary>Writes or creates a file.</summary>
    Write,

    /// <summary>Lists a directory's entries.</summary>
    List,

    /// <summary>Reads a path's metadata.</summary>
    Stat,

    /// <summary>Checks whether a path exists.</summary>
    Exists,

    /// <summary>Deletes a file or an empty directory.</summary>
    Delete,

    /// <summary>Moves or renames a file or directory.</summary>
    Move,

    /// <summary>Copies a file.</summary>
    Copy,

    /// <summary>Packs a file or directory into an archive file.</summary>
    Archive,
}
