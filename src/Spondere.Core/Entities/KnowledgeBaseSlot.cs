using Spondere.Abstractions.Infrastructure;

namespace Spondere.Core.Entities;

/// <summary>A named knowledge base slot on a project.</summary>
/// <remarks>
/// The name is authored with the project and is the slot's identity within the project. A slot holds any number
/// of bindings and may hold none: an unbound slot stays visible and is not an error until something reads it.
/// </remarks>
public sealed record KnowledgeBaseSlot
{
    /// <summary>The slot's name, such as "codebase" or "docs".</summary>
    public string Name { get; }

    /// <summary>Where the slot's content lives.</summary>
    /// <value>Empty when the slot is unbound. Never null.</value>
    public IReadOnlyList<KnowledgeBaseBinding> Bindings { get; }

    /// <summary>Creates a knowledge base slot.</summary>
    /// <param name="name">The slot's name.</param>
    /// <param name="bindings">The slot's bindings.</param>
    public KnowledgeBaseSlot(string name, IReadOnlyList<KnowledgeBaseBinding> bindings)
    {
        Name = name;
        Bindings = bindings;
    }
}

/// <summary>Whether a binding adds its location to the slot's content or takes it away.</summary>
public enum KnowledgeBaseBindingMode
{
    /// <summary>The location is part of the slot's content.</summary>
    Include,

    /// <summary>The location is taken out of the slot's content, wherever an include covers it.</summary>
    Exclude
}

/// <summary>Where a knowledge base slot's content lives: a component scope and one location.</summary>
/// <remarks>
/// Spondere stores locations, never content. A binding names a location the slot reads, or one it leaves out, and
/// the slot reads it read-only. The scope is binding-level, so one slot may mix local and server bindings. Alpha
/// serves local bindings only: a server-scoped binding is stored and surfaces as unavailable with the reason stated.
/// <para>
/// The binding is the slot's own record of what it reads. It is not a filesystem access rule and grants nothing:
/// the slot is read through its own tool, not through the gate.
/// </para>
/// </remarks>
public sealed record KnowledgeBaseBinding
{
    /// <summary>The component the path resolves on.</summary>
    public ComponentScope Scope { get; }

    /// <summary>The bound location.</summary>
    /// <value>Never null.</value>
    public string Path { get; }

    /// <summary>Whether the location is included in the slot's content or excluded from it.</summary>
    public KnowledgeBaseBindingMode Mode { get; }

    /// <summary>Whether the binding covers everything under the location.</summary>
    /// <value>True when the binding reaches into subfolders; false when it names the location alone.</value>
    public bool IncludeSubfolders { get; }

    /// <summary>Creates a binding.</summary>
    /// <param name="scope">The component the path resolves on.</param>
    /// <param name="path">The bound location.</param>
    /// <param name="mode">Whether the location is included in the slot's content or excluded from it.</param>
    /// <param name="includeSubfolders">Whether the binding covers everything under the location.</param>
    public KnowledgeBaseBinding(
        ComponentScope scope,
        string path,
        KnowledgeBaseBindingMode mode,
        bool includeSubfolders)
    {
        Scope = scope;
        Path = path;
        Mode = mode;
        IncludeSubfolders = includeSubfolders;
    }
}
