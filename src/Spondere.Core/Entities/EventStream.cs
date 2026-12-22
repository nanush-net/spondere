using Spondere.Core.Config;

namespace Spondere.Core.Entities;

/// <summary>An event stream: the record that owns a stream's identity and metadata.</summary>
public sealed record EventStream : ISpondereEntity
{
    /// <summary>The server-minted stream id.</summary>
    public string Id { get; }

    /// <summary>The stream's display name.</summary>
    /// <value>Set by the user.</value>
    public string Name { get; }

    /// <summary>The id of the instance the stream relates to.</summary>
    /// <value>Always set: a stream cannot exist without an instance.</value>
    public string InstanceRef { get; }

    /// <summary>The id of the project the stream belongs to.</summary>
    /// <value>Always set: a stream cannot exist without a project.</value>
    public string ProjectRef { get; }

    /// <summary>The saved arrangement of the panes inside the stream's viewport.</summary>
    /// <value>
    /// The layout as an opaque JSON string, or null when the stream has no saved arrangement and the factory
    /// arrangement applies.
    /// </value>
    /// <remarks>Opaque because the layout's keys are camelCase and this record's serializer renames
    /// every key it sees, which would corrupt the layout on the round trip.</remarks>
    public string? PaneLayout { get; }

    /// <summary>The timestamp of the last event appended to the stream's tape.</summary>
    /// <value>Set at creation and updated on every append. Null when the entity carries no value.</value>
    public DateTimeOffset? LastEventDateTime { get; }

    /// <summary>The name of the folder the stream is filed under in its instance's roster list.</summary>
    /// <value>Null when the stream is unfiled. Must name a folder in the owning instance's registry when set.</value>
    public string? Folder { get; }

    /// <summary>Whether the stream holds a finished run the user has not yet looked at.</summary>
    /// <value>Set when a run finishes without its outcome being seen; cleared when the user focuses the stream's tab.</value>
    public bool Unread { get; }

    /// <summary>Creates an event stream.</summary>
    /// <param name="id">Server-minted stream id.</param>
    /// <param name="name">Display name given by the user.</param>
    /// <param name="instanceRef">Id of the instance the stream relates to.</param>
    /// <param name="projectRef">Id of the project the stream belongs to.</param>
    /// <param name="paneLayout">Saved pane arrangement, or null for the factory arrangement.</param>
    /// <param name="lastEventDateTime">Timestamp of the last event on the stream's tape, or null when the entity carries no value.</param>
    /// <param name="folder">Name of the folder the stream is filed under, or null when the stream is unfiled.</param>
    /// <param name="unread">Whether the stream holds an unseen finished run. Defaults to false.</param>
    public EventStream(
        string id,
        string name,
        string instanceRef,
        string projectRef,
        string? paneLayout,
        DateTimeOffset? lastEventDateTime,
        string? folder = null,
        bool unread = false)
    {
        Id = id;
        Name = name;
        InstanceRef = instanceRef;
        ProjectRef = projectRef;
        PaneLayout = paneLayout;
        LastEventDateTime = lastEventDateTime;
        Folder = folder;
        Unread = unread;
    }
}
