namespace Spondere.Core.Entities;

/// <summary>An author's note placed on the archetype canvas.</summary>
/// <remarks>
/// A note is annotation, not graph data: it never reaches the engine, never enters the graph
/// hash, and is invisible to validation. It travels with the archetype entity, so save, load,
/// export, and crash drafts carry it with no extra machinery.
/// </remarks>
public sealed record ArchetypeNote(
    string Id,
    double X,
    double Y,
    double Width,
    double Height,
    string Text);
