namespace Spondere.Client.Gate;

/// <summary>The two access levels, Read & Write.</summary>
internal enum PathAccessLevel
{
    /// <summary>The read axis: the read, list, stat, and exists actions.</summary>
    Read,

    /// <summary>The write axis: the write and delete actions.</summary>
    Write,
}
