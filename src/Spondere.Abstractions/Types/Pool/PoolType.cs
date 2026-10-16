namespace Spondere.Abstractions.Types;

/// <summary>The source a pool's entries come from.</summary>
public enum PoolType
{
    /// <summary>A pool owned by the user and held per device.</summary>
    Local,

    /// <summary>A pool curated by an administrator.</summary>
    Server
}
