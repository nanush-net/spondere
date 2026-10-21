namespace Spondere.Abstractions.Inference;

/// <summary>Resolves an inference adapter by the key an endpoint entry names.</summary>
/// <remarks>
/// Each host registers its own implementations at its composition root. An adapter is compiled code with no
/// user-editable data, so it is a registry rather than pool data: an endpoint entry selects one by key, and the
/// keys are surfaced to the endpoint editor.
/// </remarks>
public interface IInferenceAdapterRegistry
{
    /// <summary>The keys this host can resolve.</summary>
    /// <value>Never null. Empty when no adapter is registered. The endpoint editor offers exactly these.</value>
    IReadOnlyList<string> Keys { get; }

    /// <summary>Resolves the adapter an endpoint entry names.</summary>
    /// <param name="adapterKey">The key the entry carries. Cannot be null.</param>
    /// <returns>The adapter registered under the key. Never null.</returns>
    /// <exception cref="InvalidOperationException">No adapter is registered under <paramref name="adapterKey"/>. The message names the key and the registered keys.</exception>
    IInferenceAdapter Resolve(string adapterKey);
}
