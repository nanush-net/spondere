using Spondere.Core.Entities;
using Spondere.Core.Persistence;

namespace Spondere.Client.Services.Entities;

public sealed partial class EntityService // Promoted
{
    /// <summary>Lists the current user's promotion records.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The promotion records. Empty when the user promoted nothing. Never null.</returns>
    public Task<IReadOnlyList<Promoted>> ListPromotedAsync(CancellationToken cancellationToken) =>
        _promoted.ListAsync(null, cancellationToken).AsTask();

    /// <summary>Adds an instance to the current user's roster.</summary>
    /// <remarks>The client mints the id. The record carries no display metadata, because the instance's own name is the label.</remarks>
    /// <param name="instanceRef">Id of the instance to add.</param>
    /// <param name="cancellationToken">Cancels the create.</param>
    /// <returns>The created promotion record. Never null.</returns>
    public async Task<Promoted> CreatePromotedAsync(
        string instanceRef,
        CancellationToken cancellationToken)
    {
        // The record names the user whose roster it belongs to, and the server writes it under that user's
        // directory, so the id has to be the one the session is authenticated as - not a configured default.
        Guid userId = _userIdProvider()
            ?? throw new InvalidOperationException("A promotion record needs a signed-in user.");

        Promoted promoted = new(EntityIds.NewId(), userId: userId.ToString(), instanceRef);

        promoted = await _promoted.CreateAsync(promoted, cancellationToken).AsTask();
        OnEntityCreated?.Invoke(promoted);
        return promoted;
    }

    /// <summary>Removes an instance from the current user's roster.</summary>
    /// <remarks>Promotion is a separate per-user layer, so the instance and its streams are untouched.</remarks>
    /// <param name="promotedId">Id of the promotion record to remove.</param>
    /// <param name="cancellationToken">Cancels the delete.</param>
    /// <returns>True when the record was deleted; false when it did not exist.</returns>
    public async Task<bool> DeletePromotedAsync(string promotedId, CancellationToken cancellationToken)
    {
        bool deleted = await _promoted.DeleteAsync(promotedId, cancellationToken).AsTask();
        if (deleted)
            OnPromotedDeleted?.Invoke(promotedId);
        return deleted;
    }
}
