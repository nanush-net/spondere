namespace Spondere.Client.Services.Entities;

/// <summary>The outcome of deleting an archetype.</summary>
/// <remarks>
/// An expected refusal is a typed value, not an exception: an archetype an instance references is not deleted,
/// and the caller has to name the instances so the user can remove or repoint them first.
/// </remarks>
public sealed record DeleteArchetypeResult
{
    /// <summary>The outcome's status.</summary>
    public DeleteArchetypeStatus Status { get; }

    /// <summary>The instances that reference the archetype.</summary>
    /// <value>Set when the status is Referenced; empty otherwise. Never null.</value>
    public IReadOnlyList<string> ReferencingInstanceIds { get; }

    private DeleteArchetypeResult(
        DeleteArchetypeStatus status,
        IReadOnlyList<string> referencingInstanceIds)
    {
        Status = status;
        ReferencingInstanceIds = referencingInstanceIds;
    }

    /// <summary>An archetype that was deleted.</summary>
    public static DeleteArchetypeResult Deleted() => new(DeleteArchetypeStatus.Deleted, []);

    /// <summary>An archetype that was not deleted because instances reference it.</summary>
    /// <param name="referencingInstanceIds">Ids of the instances that reference the archetype.</param>
    /// <returns>A referenced result carrying the instance ids. Never null.</returns>
    public static DeleteArchetypeResult Referenced(IReadOnlyList<string> referencingInstanceIds) =>
        new(DeleteArchetypeStatus.Referenced, referencingInstanceIds);

    /// <summary>An archetype that no longer exists, as a concurrent delete leaves it.</summary>
    public static DeleteArchetypeResult Missing() => new(DeleteArchetypeStatus.Missing, []);
}

/// <summary>What a delete request did.</summary>
public enum DeleteArchetypeStatus
{
    /// <summary>The archetype was deleted.</summary>
    Deleted,

    /// <summary>Instances reference the archetype, so it was left in place.</summary>
    Referenced,

    /// <summary>The archetype did not exist.</summary>
    Missing
}
