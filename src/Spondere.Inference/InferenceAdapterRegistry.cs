using Spondere.Abstractions.Inference;

namespace Spondere.Inference;

/// <summary>The adapters one host has registered, keyed by the name an endpoint entry carries.</summary>
/// <remarks>
/// Each host composes its own registry, so the client and the server resolve the same endpoint entry against
/// whatever adapters that process actually has. Registration is a host concern; the registry is a plain lookup.
/// </remarks>
public sealed class InferenceAdapterRegistry : IInferenceAdapterRegistry
{
    private readonly Dictionary<string, IInferenceAdapter> _adaptersByKey = [];

    /// <summary>The keys this host can resolve.</summary>
    /// <value>Never null. Empty when nothing is registered.</value>
    public IReadOnlyList<string> Keys => [.. _adaptersByKey.Keys];

    /// <summary>Registers an adapter under a key.</summary>
    /// <param name="adapterKey">The key an endpoint entry names. Cannot be null or empty.</param>
    /// <param name="adapter">The adapter to resolve under the key. Cannot be null.</param>
    /// <exception cref="ArgumentException"><paramref name="adapterKey"/> is null or empty.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="adapter"/> is null.</exception>
    /// <exception cref="InvalidOperationException">The key is already registered.</exception>
    public void Register(string adapterKey, IInferenceAdapter adapter)
    {
        if (string.IsNullOrWhiteSpace(adapterKey))
            throw new ArgumentException("An adapter key cannot be empty.", nameof(adapterKey));

        if (adapter is null)
            throw new ArgumentNullException(nameof(adapter));

        if (_adaptersByKey.ContainsKey(adapterKey))
            throw new InvalidOperationException($"An adapter is already registered under key '{adapterKey}'.");

        _adaptersByKey[adapterKey] = adapter;
    }

    /// <summary>Resolves the adapter an endpoint entry names.</summary>
    /// <param name="adapterKey">The key the entry carries.</param>
    /// <returns>The adapter registered under the key. Never null.</returns>
    /// <exception cref="InvalidOperationException">No adapter is registered under <paramref name="adapterKey"/>. The message names the key and the registered keys.</exception>
    public IInferenceAdapter Resolve(string adapterKey)
    {
        if (_adaptersByKey.TryGetValue(adapterKey, out IInferenceAdapter? adapter))
            return adapter;

        string registered = Keys.Count == 0 ? "none" : string.Join(", ", Keys);
        throw new InvalidOperationException(
            $"No inference adapter is registered under key '{adapterKey}'. Registered keys: {registered}.");
    }
}
