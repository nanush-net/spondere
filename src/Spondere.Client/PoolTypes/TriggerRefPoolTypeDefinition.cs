using Spondere.Abstractions.Types;
using Spondere.Abstractions.Types.Resources;

namespace Spondere.Client.PoolTypes;

/// <summary>Defines the trigger catalog pool: its entry fields and how a trigger reference resolves.</summary>
/// <remarks>
/// A trigger entry carries no functional data - the reference's id names a definition that exists on this
/// machine - so this definition declares no fields and keeps the base resolution, which returns the
/// reference unchanged. The entry label is included so trigger entries can be named.
/// </remarks>
public sealed class TriggerRefPoolTypeDefinition : PoolTypeDefinition<TriggerRef>
{
    /// <summary>The entry properties a trigger entry declares.</summary>
    public override IReadOnlyList<PoolEntryField> PoolEntryFields => [PoolEntryField.DisplayName];

    /// <summary>The example id the entry editor shows.</summary>
    public override string EntryIdPlaceholder => "generic-trigger";
}
