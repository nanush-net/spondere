using Spondere.Client.Services.Entities;

namespace Spondere.Client.Hubs;

/// <summary>The archetype file the browser downloads.</summary>
/// <param name="Name">The archetype's name. The browser derives the file name from it.</param>
/// <param name="Json">The archetype serialized in the storage format.</param>
public sealed record ExportArchetypeResult(string Name, string Json);

/// <summary>What an archetype import did.</summary>
public enum ImportArchetypeStatus
{
    /// <summary>The file was read and the archetype was created and it passed validation.</summary>
    Imported,

    /// <summary>The file was read and the archetype was created, but validation found issues. The archetype is kept so the issues can be fixed in the editor.</summary>
    ImportedWithIssues,

    /// <summary>The file was not readable as an archetype. Nothing was created.</summary>
    Rejected,
}

/// <summary>The outcome of importing an archetype file.</summary>
/// <remarks>
/// Rejecting is an expected outcome, so it travels here as data, not as an exception. The archetype is created
/// on both success paths, so a failed validation still leaves something to fix in the editor; the caller
/// reports the issues instead of a server-side error.
/// </remarks>
public sealed record ImportArchetypeResult
{
    /// <summary>What the import did.</summary>
    public ImportArchetypeStatus Status { get; }

    /// <summary>The id of the created archetype. Set when the status is Imported or ImportedWithIssues.</summary>
    public string? ArchetypeId { get; }

    /// <summary>The created archetype's name. Set when the status is Imported or ImportedWithIssues.</summary>
    public string? Name { get; }

    /// <summary>Why the file was rejected. Set when the status is Rejected.</summary>
    public string? Reason { get; }

    /// <summary>The validation issues the created archetype has. Set when the status is ImportedWithIssues.</summary>
    public IReadOnlyList<ValidationIssueDto> Issues { get; }

    private ImportArchetypeResult(
        ImportArchetypeStatus status,
        string? archetypeId,
        string? name,
        string? reason,
        IReadOnlyList<ValidationIssueDto> issues)
    {
        Status = status;
        ArchetypeId = archetypeId;
        Name = name;
        Reason = reason;
        Issues = issues;
    }

    /// <summary>The file was imported and the archetype passed validation.</summary>
    public static ImportArchetypeResult Imported(string archetypeId, string? name) =>
        new(ImportArchetypeStatus.Imported, archetypeId, name, null, []);

    /// <summary>The file was imported and the archetype was created, but validation found issues.</summary>
    public static ImportArchetypeResult ImportedWithIssues(string archetypeId, string? name, IReadOnlyList<ValidationIssueDto> issues) =>
        new(ImportArchetypeStatus.ImportedWithIssues, archetypeId, name, null, issues);

    /// <summary>The file was not readable as an archetype. Nothing was created.</summary>
    public static ImportArchetypeResult Rejected(string reason) =>
        new(ImportArchetypeStatus.Rejected, null, null, reason, []);

    /// <summary>Maps the service outcome onto the wire shape.</summary>
    internal static ImportArchetypeResult From(ArchetypeImportResult result) => result.Status switch
    {
        ArchetypeImportStatus.Imported => Imported(result.ArchetypeId!, result.Name),
        ArchetypeImportStatus.ImportedWithIssues => ImportedWithIssues(
            result.ArchetypeId!,
            result.Name,
            result.Issues.Select(ValidationIssueDto.From).ToList()),
        _ => Rejected(result.Reason!),
    };
}
