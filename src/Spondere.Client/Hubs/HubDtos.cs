using Spondere.Core.Config;
using Spondere.Core.Events;

namespace Spondere.Client.Hubs;

// Composite return for GetRoster. One round-trip, one cache entry.
// Browser caches this under the ['roster'] query key.
public sealed record RosterDto(
    IReadOnlyList<Promoted> Promoted,
    IReadOnlyList<Instance> Instances,
    IReadOnlyList<EventStream> Streams);