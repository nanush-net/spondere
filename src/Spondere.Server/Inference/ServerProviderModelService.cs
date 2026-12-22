using Microsoft.Extensions.Logging;
using Spondere.Abstractions.Inference;
using Spondere.Abstractions.Types;
using Spondere.Abstractions.Types.Resources;
using Spondere.Core.Persistence;
using Spondere.Inference;

namespace Spondere.Server.Inference;

/// <summary>Lists the models a server-scope provider reports.</summary>
/// <remarks>
/// The credential for a server-scope provider lives on this server and never crosses the wire, so the probe
/// runs here: the caller names an entry by its unqualified id, this resolves the provider entry from this
/// server's pool, reads the credential from this server's secret store, and performs the probe. A caller's
/// input never becomes an address: the URL comes from the entry, never from the request.
/// </remarks>
internal sealed class ServerProviderModelService
{
    private readonly FilePoolStore _poolStore;
    private readonly ISecretStore _secrets;
    private readonly ProviderModelProbe _probe;
    private readonly ILogger<ServerProviderModelService> _logger;

    /// <summary>Creates the service.</summary>
    /// <param name="poolStore">This server's pool store.</param>
    /// <param name="secrets">This server's credential store.</param>
    /// <param name="probe">The shared provider model probe.</param>
    /// <param name="logger">Diagnostic log.</param>
    public ServerProviderModelService(
        FilePoolStore poolStore,
        ISecretStore secrets,
        ProviderModelProbe probe,
        ILogger<ServerProviderModelService> logger)
    {
        _poolStore = poolStore;
        _secrets = secrets;
        _probe = probe;
        _logger = logger;
    }

    /// <summary>Lists the models of the server provider entry with the given id.</summary>
    /// <param name="entryId">The unqualified provider entry id, as stored in the pool.</param>
    /// <param name="cancellationToken">Cancels the lookup and the probe.</param>
    /// <returns>The probe outcome. The credential is never part of it. Never null.</returns>
    /// <exception cref="ArgumentException">The id is not a usable entry id.</exception>
    public async Task<ModelListResult> ListAsync(string entryId, CancellationToken cancellationToken)
    {
        if (!PoolReferenceId.IsValidEntryId(entryId))
            throw new ArgumentException(PoolReferenceId.EntryIdRuleMessage(entryId), nameof(entryId));

        IReadOnlyList<PoolDescriptor> pools = await _poolStore.ListPoolsAsync(nameof(ProviderRef), cancellationToken);

        List<PoolEntry> matches = [];
        foreach (PoolDescriptor pool in pools)
        {
            IReadOnlyList<PoolEntry> entries = await _poolStore.GetEntriesAsync(pool.Id, cancellationToken);
            matches.AddRange(entries.Where(entry => entry.Id == entryId));
        }

        if (matches.Count == 0)
            return ModelListResult.Failed(
                ModelListOutcome.Unexpected,
                $"This server has no provider entry '{entryId}'.");

        if (matches.Count > 1)
            _logger.LogWarning(
                "Provider entry id {EntryId} exists in {Count} server pools; probing the first match",
                entryId, matches.Count);

        PoolEntry entry = matches[0];
        string? baseUrl = entry.Properties?.GetValueOrDefault(ProviderPoolTypeDefinition.BaseUrlKey);

        if (string.IsNullOrWhiteSpace(baseUrl))
            return ModelListResult.Failed(
                ModelListOutcome.Unexpected,
                $"Provider entry '{entryId}' has no base URL.");

        string? apiKey = await _secrets.GetAsync(entryId, cancellationToken);
        return await _probe.ProbeAsync(baseUrl, apiKey, cancellationToken);
    }
}
