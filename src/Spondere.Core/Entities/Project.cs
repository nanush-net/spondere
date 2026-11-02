using Spondere.Core.Config;

namespace Spondere.Core.Entities;

/// <summary>The local unit of work: a named context that organizes streams and carries the work's standing data.</summary>
/// <remarks>
/// A project is user-owned and carries work-context data only: directives, the blackboard, knowledge base slots,
/// and the streams that name it. It never carries tools, archetypes, or instances - an agent brings its tools,
/// and an instance reaches the work through the stream.
/// </remarks>
public sealed record Project : ISpondereEntity
{
    /// <summary>The store-assigned entity id.</summary>
    public string Id { get; }

    /// <summary>The project's display name.</summary>
    /// <value>Set by the user. Renamable; the id is what references hold.</value>
    public string Name { get; }

    /// <summary>The project's standing instructions, one named directive each.</summary>
    /// <value>Empty when the project defines none. Never null.</value>
    public IReadOnlyList<Directive> Directives { get; }

    /// <summary>The path of the project's blackboard file.</summary>
    /// <value>Empty when no blackboard is designated. Never null.</value>
    public string BlackboardPath { get; }

    /// <summary>The project's knowledge base slots.</summary>
    /// <value>Empty when the project defines none. Never null.</value>
    public IReadOnlyList<KnowledgeBaseSlot> KnowledgeBaseSlots { get; }

    /// <summary>Creates a project.</summary>
    /// <param name="id">Store-assigned entity id.</param>
    /// <param name="name">Display name.</param>
    /// <param name="directives">Standing instructions, one named directive each.</param>
    /// <param name="blackboardPath">Path of the blackboard file, or an empty string when none is designated.</param>
    /// <param name="knowledgeBaseSlots">Knowledge base slots.</param>
    public Project(
        string id,
        string name,
        IReadOnlyList<Directive> directives,
        string blackboardPath,
        IReadOnlyList<KnowledgeBaseSlot> knowledgeBaseSlots)
    {
        Id = id;
        Name = name;
        Directives = directives;
        BlackboardPath = blackboardPath;
        KnowledgeBaseSlots = knowledgeBaseSlots;
    }
}

/// <summary>One named set of standing instructions on a project.</summary>
/// <remarks>The name labels the directive in the project detail surface; the text applies to all work in the project.</remarks>
public sealed record Directive
{
    /// <summary>The directive's name.</summary>
    public string Name { get; }

    /// <summary>The directive's text, as markdown.</summary>
    public string Text { get; }

    /// <summary>Creates a directive.</summary>
    /// <param name="name">The directive's name.</param>
    /// <param name="text">The directive's text, as markdown.</param>
    public Directive(string name, string text)
    {
        Name = name;
        Text = text;
    }
}
