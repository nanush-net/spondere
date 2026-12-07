using System.Diagnostics.CodeAnalysis;

namespace Spondere.Abstractions.Tools;

/// <summary>What a tool sees of its invocation: its parameters, its capabilities, and its stream.</summary>
public interface IToolContext
{
    /// <summary>The validated argument values, keyed by parameter name.</summary>
    IReadOnlyDictionary<string, object> ParameterValues { get; }

    /// <summary>The id of the stream the tool runs on.</summary>
    string StreamId { get; }

    /// <summary>Gets a capability by type.</summary>
    /// <typeparam name="T">The capability's interface.</typeparam>
    /// <returns>The capability, or null when the tool did not declare it.</returns>
    T? GetCapability<T>() where T : class;

    /// <summary>Gets a capability by type.</summary>
    /// <typeparam name="T">The capability's interface.</typeparam>
    /// <param name="capability">The capability when the tool declared it; null otherwise.</param>
    /// <returns>True when the capability was declared.</returns>
    bool TryGetCapability<T>(out T? capability) where T : class;
}
