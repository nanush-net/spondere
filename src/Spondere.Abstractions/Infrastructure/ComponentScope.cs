namespace Spondere.Abstractions.Infrastructure;

/// <summary>The source a pool's entries come from.</summary>
public enum ComponentScope
{
    /// <summary>A pool owned by the user and held per device.</summary>
    Local,

    /// <summary>A pool curated by an administrator.</summary>
    Server
}
