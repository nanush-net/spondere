using Spondere.Abstractions;
using Spondere.Abstractions.Infrastructure;
using Spondere.Abstractions.Types;

namespace Spondere.Config;

/// <summary>Reads pool entries for config resolution.</summary>
/// <remarks>
/// The seam the config layer depends on. The client's PoolService implements it. The config layer never
/// depends on the client assembly.
/// Every read takes a scope, so a qualified reference resolves only within the scope it names.
/// </remarks>
public interface IPoolEntryProvider
{
    /// <summary>Gets the entries of one type within a scope.</summary>
    /// <param name="typeName">The type name to look up.</param>
    /// <param name="scope">The scope to read. Null merges both scopes.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The merged entries. Empty when no pool holds entries. Never null.</returns>
    Task<IReadOnlyList<PoolEntry>> GetEntriesAsync(string typeName, ComponentScope? scope, CancellationToken cancellationToken);

    /// <summary>Lists the pools of one type within a scope.</summary>
    /// <param name="typeName">The type name to look up.</param>
    /// <param name="scope">The scope to read. Null merges both scopes.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The pools. Empty when none exist. Never null.</returns>
    Task<IReadOnlyList<PoolDescriptor>> ListPoolsAsync(string typeName, ComponentScope? scope, CancellationToken cancellationToken);
}
