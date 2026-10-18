using Spondere.Abstractions.Types;

namespace Spondere.Config;

/// <summary>Reads pool entries for config resolution.</summary>
/// <remarks>
/// The seam the config layer depends on. The client's PoolService implements it. The config layer
/// never depends on the client assembly.
/// </remarks>
public interface IPoolEntryProvider
{
    /// <summary>Gets all entries from all pools of a type.</summary>
    /// <param name="typeName">The type name to look up.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The merged entries. Empty when no pool holds entries. Never null.</returns>
    Task<IReadOnlyList<PoolEntry>> GetEntriesAsync(string typeName, CancellationToken cancellationToken);

    /// <summary>Lists all pools of a type.</summary>
    /// <param name="typeName">The type name to look up.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The pools. Empty when none exist. Never null.</returns>
    Task<IReadOnlyList<PoolDescriptor>> ListPoolsAsync(string typeName, CancellationToken cancellationToken);
}