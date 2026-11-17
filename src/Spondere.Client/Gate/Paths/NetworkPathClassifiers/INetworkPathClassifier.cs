namespace Spondere.Client.Gate;

/// <summary>Answers whether a path lives on a network filesystem.</summary>
/// <remarks>
/// The answer describes the filesystem the path lives on, or would live on when the path does not exist yet. The
/// check reads the filesystem's type and never the file's content.
/// <para>
/// Three implementations, one per platform, behind this interface. The composition root picks by platform, and
/// no caller knows which implementation it holds.
/// </para>
/// </remarks>
internal interface INetworkPathClassifier
{
    /// <summary>Reports whether a path lives on a network filesystem.</summary>
    /// <param name="canonicalPath">The canonical path to classify.</param>
    /// <returns>True when the path lives on a network filesystem.</returns>
    /// <exception cref="IOException">The platform query for the path's filesystem fails.</exception>
    bool IsNetworkPath(string canonicalPath);
}
