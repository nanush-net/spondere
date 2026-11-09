using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Spondere.Abstractions.Inference;
using Spondere.Abstractions.Infrastructure;
using Spondere.Abstractions.Types;
using Spondere.Client.Services;
using Spondere.Client.Services.Pools;
using Spondere.Client.Config;

namespace Spondere.Client.Hubs;

/// <summary>The hub the browser holds for pools and the endpoint credentials they carry.</summary>
[Authorize]
public sealed class PoolHub : Hub
{
    private readonly PoolService _poolService;
    private readonly SecretService _secrets;
    private readonly GraphTypeRegistry _graphTypeRegistry;
    private readonly IInferenceAdapterRegistry _adapterRegistry;

    public PoolHub(
        PoolService poolService,
        SecretService secrets,
        GraphTypeRegistry graphTypeRegistry,
        IInferenceAdapterRegistry adapterRegistry)
    {
        _poolService = poolService;
        _secrets = secrets;
        _graphTypeRegistry = graphTypeRegistry;
        _adapterRegistry = adapterRegistry;
    }

    /// <summary>Lists the types that can hold pools.</summary>
    public Task<IReadOnlyList<PoolTypeSummaryDto>> GetPoolTypes()
    {
        // The definition is resolved once per type: the entry fields and the id placeholder both come from it.
        IReadOnlyList<PoolTypeSummaryDto> types = _graphTypeRegistry.GetPoolEligibleTypes()
            .Select(type =>
            {
                IPoolTypeDefinition? definition = _graphTypeRegistry.ResolvePoolTypeDefinition(type.TypeName);

                return new PoolTypeSummaryDto(
                    type.TypeName,
                    type.Label,
                    definition?.EntryIdPlaceholder ?? "entry-id",
                    ToEntryFieldDtos(definition));
            })
            .ToList();

        return Task.FromResult(types);
    }

    private static IReadOnlyList<PoolEntryFieldDto> ToEntryFieldDtos(IPoolTypeDefinition? definition) =>
        (definition?.PoolEntryFields ?? [])
            .Select(field => new PoolEntryFieldDto(
                field.Key,
                field.Label,
                field.Tooltip,
                field.Placeholder,
                field.Required,
                field.Widget?.ToString(),
                field.TargetTypeName))
            .ToList();

    /// <summary>Lists the pools for a type.</summary>
    public async Task<IReadOnlyList<PoolDescriptorDto>> GetPools(string typeName, ComponentScope? scope)
    {
        IReadOnlyList<PoolDescriptor> pools = await _poolService.ListPoolsAsync(
            typeName, scope, Context.ConnectionAborted);

        return pools.Select(ToPoolDescriptorDto).ToList();
    }

    /// <summary>Lists the adapter keys the client process can resolve.</summary>
    public Task<IReadOnlyList<string>> GetAdapterKeys()
        => Task.FromResult(_adapterRegistry.Keys);

    /// <summary>Reports whether an endpoint has a stored credential.</summary>
    /// <remarks>The answer comes from the store belonging to the entry's pool scope.</remarks>
    public async Task<bool> HasEndpointSecret(string poolId, string endpointEntryId)
    {
        ComponentScope scope = await RequirePoolScopeAsync(poolId);
        return await _secrets.HasAsync(scope, endpointEntryId, Context.ConnectionAborted);
    }

    /// <summary>Stores an endpoint's credential where the endpoint dispatches.</summary>
    /// <remarks>A server-scope credential leaves this process for the server in the clear.</remarks>
    public async Task SetEndpointSecret(string poolId, string endpointEntryId, string apiKey)
    {
        ComponentScope scope = await RequirePoolScopeAsync(poolId);
        await _secrets.SetAsync(scope, endpointEntryId, apiKey, Context.ConnectionAborted);
    }

    /// <summary>Removes an endpoint's credential from where the endpoint dispatches.</summary>
    public async Task<bool> ClearEndpointSecret(string poolId, string endpointEntryId)
    {
        ComponentScope scope = await RequirePoolScopeAsync(poolId);
        return await _secrets.DeleteAsync(scope, endpointEntryId, Context.ConnectionAborted);
    }

    /// <summary>Reads the scope of a pool.</summary>
    private async Task<ComponentScope> RequirePoolScopeAsync(string poolId)
    {
        PoolDescriptor? descriptor = await _poolService.FindPoolAsync(poolId, Context.ConnectionAborted);

        if (descriptor is null)
            throw new InvalidOperationException($"Pool '{poolId}' was not found in any scope.");

        return descriptor.ComponentScope;
    }

    /// <summary>Creates a pool.</summary>
    public async Task<PoolDescriptorDto> CreatePool(string typeName, ComponentScope scope, string name)
    {
        PoolDescriptor descriptor = await _poolService.CreatePoolAsync(
            typeName, scope, name, Context.ConnectionAborted);
        return ToPoolDescriptorDto(descriptor);
    }

    /// <summary>Renames a pool.</summary>
    public Task RenamePool(string poolId, string newName)
        => _poolService.RenamePoolAsync(poolId, newName, Context.ConnectionAborted);

    /// <summary>Deletes a pool.</summary>
    public Task DeletePool(string poolId)
        => _poolService.DeletePoolAsync(poolId, Context.ConnectionAborted);

    /// <summary>Gets a pool's entries.</summary>
    public async Task<IReadOnlyList<PoolEntryDto>> GetPoolEntries(string poolId)
    {
        IReadOnlyList<PoolEntry> entries = await _poolService.GetPoolEntriesAsync(poolId, Context.ConnectionAborted);
        return entries.Select(ToPoolEntryDto).ToList();
    }

    /// <summary>Gets a single entry from a pool.</summary>
    public async Task<PoolEntryDto?> GetPoolEntry(string poolId, string entryId)
    {
        PoolEntry? entry = await _poolService.GetEntryAsync(poolId, entryId, Context.ConnectionAborted);
        return entry is null ? null : ToPoolEntryDto(entry);
    }

    /// <summary>Adds an entry to a pool.</summary>
    /// <remarks>The reply carries the stored entry, which the write may have rewritten.</remarks>
    public async Task<PoolEntryDto> AddPoolEntry(string poolId, PoolEntryDto entry)
    {
        PoolEntry poolEntry = new() { Id = entry.Id, Properties = entry.Properties };
        await _poolService.AddEntryAsync(poolId, poolEntry, Context.ConnectionAborted);

        // The store may have rewritten the entry, so the reply is read back rather than echoed: the UI shows what
        // was saved, not what was typed.
        return await ReadBackAsync(poolId, poolEntry.Id);
    }

    /// <summary>Replaces an entry in a pool, allowing its id to change.</summary>
    /// <remarks>The reply carries the stored entry, which the write may have rewritten.</remarks>
    public async Task<PoolEntryDto> UpdatePoolEntry(string poolId, string originalId, PoolEntryDto entry)
    {
        PoolEntry poolEntry = new() { Id = entry.Id, Properties = entry.Properties };
        await _poolService.UpdateEntryAsync(poolId, originalId, poolEntry, Context.ConnectionAborted);
        return await ReadBackAsync(poolId, poolEntry.Id);
    }

    /// <summary>Removes an entry from a pool.</summary>
    public Task RemovePoolEntry(string poolId, string entryId)
        => _poolService.RemoveEntryAsync(poolId, entryId, Context.ConnectionAborted);

    /// <summary>Reads a just-written entry back out of its pool.</summary>
    private async Task<PoolEntryDto> ReadBackAsync(string poolId, string entryId)
    {
        PoolEntry? stored = await _poolService.GetEntryAsync(poolId, entryId, Context.ConnectionAborted);

        if (stored is null)
            throw new InvalidOperationException($"Pool '{poolId}' did not keep entry '{entryId}'.");

        return ToPoolEntryDto(stored);
    }

    private static PoolDescriptorDto ToPoolDescriptorDto(PoolDescriptor descriptor) =>
        new(descriptor.Id, descriptor.Name, descriptor.TypeName, descriptor.ComponentScope);

    private static PoolEntryDto ToPoolEntryDto(PoolEntry entry) =>
        new(entry.Id, entry.Properties);
}
