using Spondere.Client.Engine.Validation;

namespace Spondere.Client.Services.Entities;

/// <summary>What importing an archetype file did.</summary>
internal enum ArchetypeImportStatus
{
    /// <summary>The file was read, the archetype was created, and it passed validation.</summary>
    Imported,

    /// <summary>The file was read and the archetype was created, but validation found issues. The archetype is kept so the issues can be fixed.</summary>
    ImportedWithIssues,

    /// <summary>The file was not readable as an archetype. Nothing was created.</summary>
    Rejected,
}

/// <summary>The outcome of importing an archetype file.</summary>
/// <remarks>
/// Rejection is an expected outcome, so it travels here as data, not as an exception. The archetype is created
/// on both success paths; validation failure keeps the archetype so the issues can be fixed in the editor.
/// </remarks>
internal sealed record ArchetypeImportResult
{
    /// <summary>What the import did.</summary>
    public ArchetypeImportStatus Status { get; }

    /// <summary>The created archetype's id. Set when the status is Imported or ImportedWithIssues.</summary>
    public string? ArchetypeId { get; }

    /// <summary>The created archetype's name. Set when the status is Imported or ImportedWithIssues.</summary>
    public string? Name { get; }

    /// <summary>Why the file was rejected. Set when the status is Rejected.</summary>
    public string? Reason { get; }

    /// <summary>The validation issues the created archetype has. Set when the status is ImportedWithIssues.</summary>
    public IReadOnlyList<ValidationIssue> Issues { get; }

    private ArchetypeImportResult(
        ArchetypeImportStatus status,
        string? archetypeId,
        string? name,
        string? reason,
        IReadOnlyList<ValidationIssue> issues)
    {
        Status = status;
        ArchetypeId = archetypeId;
        Name = name;
        Reason = reason;
        Issues = issues;
    }

    /// <summary>The file was imported and the archetype passed validation.</summary>
    public static ArchetypeImportResult Imported(string archetypeId, string? name) =>
        new(ArchetypeImportStatus.Imported, archetypeId, name, null, []);

    /// <summary>The file was imported and the archetype was created, but validation found issues.</summary>
    public static ArchetypeImportResult ImportedWithIssues(string archetypeId, string? name, IReadOnlyList<ValidationIssue> issues) =>
        new(ArchetypeImportStatus.ImportedWithIssues, archetypeId, name, null, issues);

    /// <summary>The file was not readable as an archetype. Nothing was created.</summary>
    public static ArchetypeImportResult Rejected(string reason) =>
        new(ArchetypeImportStatus.Rejected, null, null, reason, []);
}
