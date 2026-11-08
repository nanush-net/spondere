namespace Spondere.Abstractions.Types;

/// <summary>A graph type whose value is a reference into a pool.</summary>
/// <remarks>
/// Every pool type implements this interface, which is what lets the config pipeline resolve a reference
/// without knowing the type: the entry id is always read from the same member, so a new pool type needs no
/// change to the picker, the definition base, or any other consumer.
/// A type that declares <see cref="GraphTypeDefinition.SupportsPool"/> must implement this interface.
/// </remarks>
public interface IPoolReference
{
    /// <summary>The id of the pool entry this value references.</summary>
    /// <value>The match key validation uses against the pool's entries. Empty when the value is not a pool reference.</value>
    string PoolEntryId { get; }
}
