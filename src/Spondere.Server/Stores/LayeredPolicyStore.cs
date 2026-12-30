using Spondere.Core.Persistence;

namespace Spondere.Server.Stores;

/// <summary>Where an instance id lives, for routing policy writes.</summary>
/// <param name="IsShared">Whether the instance lives in the shared store. False when no instance holds the id.</param>
/// <param name="OwnerId">The owner id on the stored instance, or null when none is set or no instance holds the id.</param>
internal readonly record struct PolicyLocation(bool IsShared, string? OwnerId);

/// <summary>A policy store layered over a caller's private store and the shared store.</summary>
/// <remarks>
/// Reads return the caller's private store when it holds rules, and the shared store otherwise.
/// Writes route by where the instance lives: the private store for a private or unfound id, the shared store for a shared instance.
/// A write to a shared instance requires the caller to own it or hold the admin role.
/// </remarks>
/// <typeparam name="T">The rule type the store holds.</typeparam>
internal sealed class LayeredPolicyStore<T> : IPolicyStore<T>
{
    private readonly IPolicyStore<T> _privateStore;
    private readonly IPolicyStore<T> _sharedStore;
    private readonly Func<string, CancellationToken, ValueTask<PolicyLocation>> _locate;
    private readonly string _userId;
    private readonly bool _isAdmin;

    /// <summary>Creates the layered store.</summary>
    /// <param name="privateStore">The caller's private policy store.</param>
    /// <param name="sharedStore">The shared policy store.</param>
    /// <param name="locate">Locates the instance an id belongs to.</param>
    /// <param name="userId">Id of the caller.</param>
    /// <param name="isAdmin">Whether the caller holds the admin role.</param>
    internal LayeredPolicyStore(
        IPolicyStore<T> privateStore,
        IPolicyStore<T> sharedStore,
        Func<string, CancellationToken, ValueTask<PolicyLocation>> locate,
        string userId,
        bool isAdmin)
    {
        _privateStore = privateStore;
        _sharedStore = sharedStore;
        _locate = locate;
        _userId = userId;
        _isAdmin = isAdmin;
    }

    /// <inheritdoc/>
    /// <remarks>Reads the private store first; when the private store holds no rules, reads the shared store.</remarks>
    public async Task<IReadOnlyList<T>> ReadAsync(string scopeId, CancellationToken cancellationToken)
    {
        IReadOnlyList<T> mine = await _privateStore.ReadAsync(scopeId, cancellationToken);
        if (mine.Count > 0)
            return mine;

        return await _sharedStore.ReadAsync(scopeId, cancellationToken);
    }

    /// <inheritdoc/>
    /// <remarks>A shared instance's policy may be written only by its owner or an admin. A private or unfound id is written to the private store.</remarks>
    /// <exception cref="SharedEntityForbiddenException">The instance lives in the shared store and the caller is neither its owner nor an admin.</exception>
    public async Task WriteAsync(string scopeId, IReadOnlyList<T> rules, CancellationToken cancellationToken)
    {
        PolicyLocation location = await _locate(scopeId, cancellationToken);

        if (!location.IsShared)
        {
            await _privateStore.WriteAsync(scopeId, rules, cancellationToken);
            return;
        }

        if (!_isAdmin && location.OwnerId != _userId)
            throw new SharedEntityForbiddenException("This instance is shared and its policy may only be changed by its owner or an admin.");

        await _sharedStore.WriteAsync(scopeId, rules, cancellationToken);
    }
}
