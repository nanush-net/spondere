using Spondere.Abstractions.Inference;
using Spondere.Abstractions.Infrastructure;
using Spondere.Abstractions.Types;
using Spondere.Abstractions.Types.Resources;
using Spondere.Client.Server;
using Spondere.Inference;

namespace Spondere.Client.Services.Pools;

/// <summary>Lists the models a provider reports, routing the probe to where the provider's credential lives.</summary>
/// <remarks>
/// A client-scope provider dispatches here, so its credential is read from this machine's secret store and the
/// probe runs from this process. A server-scope provider dispatches on the server, so the credential stays
/// there: the probe is relayed to the server, which answers with the same result shape. The browser never
/// sees a credential on either path.
/// </remarks>
public sealed class ProviderModelService
{
    private readonly PoolService _pools;
    private readonly SecretService _secrets;
    private readonly ProviderModelProbe _probe;
    private readonly RemoteProviderModelProbe _remote;

    /// <summary>Creates the service.</summary>
    internal ProviderModelService(
        PoolService pools,
        SecretService secrets,
        ProviderModelProbe probe,
        RemoteProviderModelProbe remote)
    {
        _pools = pools;
        _secrets = secrets;
        _probe = probe;
        _remote = remote;
    }

    /// <summary>Lists the models of the provider a reference names.</summary>
    /// <param name="qualifiedProviderRef">The provider reference, scope-qualified (for example <c>client/ollama</c>).</param>
    /// <param name="cancellationToken">Cancels the resolution and the probe.</param>
    /// <returns>The probe outcome. Never null; an unresolvable or malformed reference is a typed failure, not an exception.</returns>
    public async Task<ModelListResult> ListAsync(string qualifiedProviderRef, CancellationToken cancellationToken)
    {
        if (!PoolReferenceId.TrySplit(qualifiedProviderRef, out ComponentScope scope, out string entryId))
        {
            return ModelListResult.Failed(
                ModelListOutcome.Unexpected,
                "The provider reference is not qualified with a scope. Pick the provider again.");
        }

        if (scope == ComponentScope.Server)
        {
            try
            {
                return await _remote.ListAsync(entryId, cancellationToken);
            }
            catch (HttpRequestException exception)
            {
                return ModelListResult.Failed(
                    ModelListOutcome.Unreachable,
                    $"The server could not list the provider's models ({exception.Message}).");
            }
        }

        IReadOnlyList<PoolEntry> entries = await _pools.GetEntriesAsync(
            nameof(ProviderRef), ComponentScope.Client, cancellationToken);

        PoolEntry? entry = entries.FirstOrDefault(candidate => candidate.Id == entryId);

        if (entry is null)
            return ModelListResult.Failed(
                ModelListOutcome.Unexpected,
                $"No local provider entry '{entryId}'. It may have been removed - pick the provider again.");

        string? baseUrl = entry.Properties?.GetValueOrDefault(ProviderPoolTypeDefinition.BaseUrlKey);

        if (string.IsNullOrWhiteSpace(baseUrl))
            return ModelListResult.Failed(
                ModelListOutcome.Unexpected,
                $"Provider entry '{entryId}' has no base URL.");

        string? apiKey = await _secrets.GetAsync(ComponentScope.Client, entryId, cancellationToken);
        return await _probe.ProbeAsync(baseUrl, apiKey, cancellationToken);
    }
}
