using Spondere.Abstractions.Capabilities.Interfaces;
using Spondere.Client.Gate;

namespace Spondere.Client.Capabilities;

// The gate-fed filesystem: the class is split by concern, one partial file per concern.
/// <summary>The IFileSystemAccess implementation: checks every touched path against the envelope, then performs the IO.</summary>
/// <remarks>
/// One instance serves one tool call, bound to the envelope the gate produced for that call.
/// A move or copy checks both the source and the destination.
/// </remarks>
internal sealed partial class FileSystemAccess : IFileSystemAccess
{
    private readonly GatePathScopeEnvelope _envelope;

    /// <summary>Creates the access over one call's envelope.</summary>
    /// <param name="envelope">The envelope the gate produced for the call.</param>
    internal FileSystemAccess(GatePathScopeEnvelope envelope)
    {
        _envelope = envelope;
    }
}
