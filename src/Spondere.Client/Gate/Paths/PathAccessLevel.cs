namespace Spondere.Client.Gate;

/// <summary>The two access levels a path touch carries: Read and Write.</summary>
internal enum PathAccessLevel
{
    /// <summary>Any action that leaves the target unchanged.</summary>
    Read,

    /// <summary>Any action that changes the target.</summary>
    Write,
}
