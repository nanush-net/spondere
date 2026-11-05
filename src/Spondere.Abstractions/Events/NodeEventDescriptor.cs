namespace Spondere.Abstractions.Events;

/// <summary>One event a node declares or uses.</summary>
/// <remarks>
/// This entry is used for events the node emits directly or events the engine emits on the node's behalf
/// through a capability the node declares, for example the thinking-started event that comes with the
/// content-stream capability's thinking channel. The declaration is the node author's statement to
/// consumers, the engine never enforces it, so a node can emit an event it does not
/// declare, exactly as it can ignore a port it declares.
/// </remarks>
/// <param name="Type">The event's type name.</param>
/// <param name="Description">The event's display description, shown wherever the event is named to a user. Never null.</param>
public sealed record NodeEventDescriptor(string Type, string Description);
