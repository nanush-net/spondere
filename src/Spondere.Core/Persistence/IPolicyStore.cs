namespace Spondere.Core.Persistence;

/// <summary>A policy store that holds one set of rules per scope.</summary>
/// <remarks>
/// The whole set is replaced on every write. One write path per store is the discipline a future signing
/// scheme gates.
/// </remarks>
/// <typeparam name="T">The rule type the store holds.</typeparam>
public interface IPolicyStore<T>
{
    /// <summary>Reads the rules for one scope.</summary>
    /// <param name="userId">The signed-in user's id. The local store uses it to build the path; the remote store ignores it, because the server resolves the user from the auth token.</param>
    /// <param name="scopeId">The id the rules are keyed by: a project id for path rules, an instance id for tool rules.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The rules. Empty when the store holds none for the scope. Never null.</returns>
    Task<IReadOnlyList<T>> ReadAsync(Guid userId, string scopeId, CancellationToken cancellationToken);

    /// <summary>Replaces the rules for one scope as one atomic write.</summary>
    /// <param name="userId">The signed-in user's id. The local store uses it to build the path; the remote store ignores it, because the server resolves the user from the auth token.</param>
    /// <param name="scopeId">The id the rules are keyed by.</param>
    /// <param name="rules">The full set of rules to store.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    Task WriteAsync(Guid userId, string scopeId, IReadOnlyList<T> rules, CancellationToken cancellationToken);
}
