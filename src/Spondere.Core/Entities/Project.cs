using Spondere.Core.Config;

namespace Spondere.Core.Entities;

/// <summary>The local unit of work: a named context that organizes streams and carries the work's standing data.</summary>
/// <remarks>
/// A project is user-owned and carries work-context data only: the streams that name it. It never carries
/// tools, archetypes, or instances - an agent brings its tools, and an instance reaches the work through the stream.
/// </remarks>
public sealed record Project : ISpondereEntity
{
    /// <summary>The store-assigned entity id.</summary>
    public string Id { get; }

    /// <summary>The project's display name.</summary>
    /// <value>Set by the user. Renamable; the id is what references hold.</value>
    public string Name { get; }

    /// <summary>Creates a project.</summary>
    /// <param name="id">Store-assigned entity id.</param>
    /// <param name="name">Display name.</param>
    public Project(string id, string name)
    {
        Id = id;
        Name = name;
    }
}
