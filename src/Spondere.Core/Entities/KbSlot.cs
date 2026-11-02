using Spondere.Abstractions.Infrastructure;

namespace Spondere.Core.Entities;

/// <summary>A named knowledge base slot on a project.</summary>
/// <remarks>
/// The name is authored with the project and is the slot's identity within the project. The binding is
/// user-supplied on the user's machine and may be absent: an unbound slot stays visible and is not an error
/// until something reads it.
/// </remarks>
public sealed record KbSlot
{
    /// <summary>The slot's name, such as "codebase" or "docs".</summary>
    public string Name { get; }

    /// <summary>Where the slot's content lives.</summary>
    /// <value>Null when the slot is unbound.</value>
    public KbBinding? Binding { get; }

    /// <summary>Creates a knowledge base slot.</summary>
    /// <param name="name">The slot's name.</param>
    /// <param name="binding">The slot's binding, or null when unbound.</param>
    public KbSlot(string name, KbBinding? binding)
    {
        Name = name;
        Binding = binding;
    }
}

/// <summary>Where a knowledge base slot's content lives: a component scope and a set of paths.</summary>
/// <remarks>
/// Spondere stores locations, never content. The scope is binding-level, so one project may mix local and server
/// bindings. Alpha serves local bindings only: a server-scoped binding is stored and surfaces as unbound with
/// the reason stated.
/// </remarks>
public sealed record KbBinding
{
    /// <summary>The component the paths resolve on.</summary>
    public ComponentScope Scope { get; }

    /// <summary>The bound locations: folders, files, or both.</summary>
    /// <value>Empty when the binding names no location. Never null.</value>
    public IReadOnlyList<string> Paths { get; }

    /// <summary>Creates a binding.</summary>
    /// <param name="scope">The component the paths resolve on.</param>
    /// <param name="paths">The bound locations.</param>
    public KbBinding(ComponentScope scope, IReadOnlyList<string> paths)
    {
        Scope = scope;
        Paths = paths;
    }
}
