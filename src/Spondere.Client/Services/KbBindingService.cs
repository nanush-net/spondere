using Spondere.Abstractions.Infrastructure;
using Spondere.Client.Configuration;
using Spondere.Client.Policy;
using Spondere.Core.Entities;

namespace Spondere.Client.Services;

/// <summary>Owns the knowledge base bind flow.</summary>
/// <remarks>
/// Binding writes the entity first and the read-only grants second: a failed grant leaves the binding stored and
/// the grant missing, which is visible in File Access and re-bindable, while the reverse order would leave grants
/// for a binding that does not exist.
/// </remarks>
public sealed class KbBindingService
{
    // The client's own protected zones, and the operating system's credential locations. Names under the user's
    // profile only: the profile directory is resolved at run time, so no absolute path enters the code.
    private static readonly string[] CredentialFolderNames =
    [
        ".ssh",
        ".gnupg",
        ".aws",
        ".azure",
        ".kube",
        Path.Combine(".config", "gcloud"),
    ];

    private readonly EntityService _entityService;
    private readonly PathPolicyStore _policyStore;
    private readonly ClientDataLayout _layout;

    /// <summary>Creates the service.</summary>
    /// <remarks>The constructor stays internal because the client's layout is internal; only this assembly composes the service.</remarks>
    /// <param name="entityService">The seam onto the project entity.</param>
    /// <param name="policyStore">The policy folder, where the read-only grants are written.</param>
    /// <param name="layout">The client's layout, which supplies the protected zones' locations.</param>
    internal KbBindingService(EntityService entityService, PathPolicyStore policyStore, ClientDataLayout layout)
    {
        _entityService = entityService;
        _policyStore = policyStore;
        _layout = layout;
    }

    /// <summary>Binds a slot to local paths and grants read-only access to each.</summary>
    /// <remarks>
    /// An existing read-write rule for a path is never narrowed, because the grant adds access and does not
    /// restate it. A path inside a protected zone or a credential location is refused before anything is written.
    /// </remarks>
    /// <param name="userId">Id of the user the project belongs to.</param>
    /// <param name="projectId">Id of the project holding the slot.</param>
    /// <param name="slotName">Name of the slot to bind.</param>
    /// <param name="paths">The local paths to bind.</param>
    /// <param name="cancellationToken">Cancels the reads and writes.</param>
    /// <returns>The outcome. Never null.</returns>
    public async Task<KbBindResult> BindKbAsync(
        string userId,
        string projectId,
        string slotName,
        IReadOnlyList<string> paths,
        CancellationToken cancellationToken)
    {
        Project? project = await _entityService.GetProjectAsync(projectId, cancellationToken);

        if (project is null)
            return KbBindResult.Refused($"Project '{projectId}' was not found.");

        if (project.KbSlots.All(slot => slot.Name != slotName))
            return KbBindResult.Refused($"Project '{project.Name}' has no knowledge base slot named '{slotName}'.");

        if (paths.Count == 0)
            return KbBindResult.Refused("A binding needs at least one path.");

        List<string> canonicalPaths = new();

        foreach (string path in paths)
        {
            string canonicalPath = Path.GetFullPath(path);

            if (IsSensitivePath(canonicalPath))
                return KbBindResult.Refused(
                    $"'{canonicalPath}' is a protected or credential location and cannot be bound.");

            canonicalPaths.Add(canonicalPath);
        }

        KbBinding binding = new(ComponentScope.Local, canonicalPaths);
        List<KbSlot> slots = project.KbSlots
            .Select(slot => slot.Name == slotName ? new KbSlot(slot.Name, binding) : slot)
            .ToList();

        Project updated = new(project.Id, project.Name, project.Directives, project.BlackboardPath, slots);
        await _entityService.UpdateProjectAsync(updated, cancellationToken);

        foreach (string canonicalPath in canonicalPaths)
        {
            await _policyStore.GrantReadOnlyAccessAsync(
                userId, projectId, canonicalPath, includeSubfolders: true, cancellationToken);
        }

        return KbBindResult.Applied();
    }

    /// <summary>Clears a slot's binding, leaving its path rules in place.</summary>
    /// <remarks>The user granted those rules; unbinding a knowledge base does not silently revoke access.</remarks>
    /// <param name="userId">Id of the user the project belongs to.</param>
    /// <param name="projectId">Id of the project holding the slot.</param>
    /// <param name="slotName">Name of the slot to unbind.</param>
    /// <param name="cancellationToken">Cancels the read and the write.</param>
    /// <returns>The outcome. Never null.</returns>
    public async Task<KbBindResult> UnbindKbAsync(
        string userId,
        string projectId,
        string slotName,
        CancellationToken cancellationToken)
    {
        Project? project = await _entityService.GetProjectAsync(projectId, cancellationToken);

        if (project is null)
            return KbBindResult.Refused($"Project '{projectId}' was not found.");

        if (project.KbSlots.All(slot => slot.Name != slotName))
            return KbBindResult.Refused($"Project '{project.Name}' has no knowledge base slot named '{slotName}'.");

        List<KbSlot> slots = project.KbSlots
            .Select(slot => slot.Name == slotName ? new KbSlot(slot.Name, binding: null) : slot)
            .ToList();

        Project updated = new(project.Id, project.Name, project.Directives, project.BlackboardPath, slots);
        await _entityService.UpdateProjectAsync(updated, cancellationToken);

        return KbBindResult.Applied();
    }

    /// <summary>Reports whether a path names a protected or credential location.</summary>
    /// <remarks>
    /// A config-time check on what a binding may name, not a gate. It refuses the client's own protected zones and
    /// the operating system's credential locations, so a binding cannot pull the user's secrets into a knowledge
    /// base. Runtime access stays the gate's business; the server-delivered deny patterns are not built yet.
    /// </remarks>
    /// <param name="canonicalPath">The path to classify. Must be absolute and canonical.</param>
    /// <returns>True when the path is inside a protected zone or a credential location.</returns>
    private bool IsSensitivePath(string canonicalPath)
    {
        if (IsWithin(canonicalPath, _layout.PolicyRoot) || IsWithin(canonicalPath, _layout.SecretsRoot))
            return true;

        string profileDirectory = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        foreach (string folderName in CredentialFolderNames)
        {
            if (IsWithin(canonicalPath, Path.Combine(profileDirectory, folderName)))
                return true;
        }

        // A dotenv file is a credential file wherever it sits, so the name is checked rather than the directory.
        string fileName = Path.GetFileName(canonicalPath);

        return fileName.Equals(".env", StringComparison.OrdinalIgnoreCase)
            || fileName.StartsWith(".env.", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Reports whether a path is a directory or lies inside it.</summary>
    /// <param name="canonicalPath">The path to test. Must be absolute and canonical.</param>
    /// <param name="directory">The directory to test against.</param>
    /// <returns>True when the path is the directory or sits under it; false otherwise.</returns>
    private static bool IsWithin(string canonicalPath, string directory)
    {
        string canonicalDirectory = Path.GetFullPath(directory);

        if (canonicalPath.Equals(canonicalDirectory, StringComparison.Ordinal))
            return true;

        string prefix = canonicalDirectory.EndsWith(Path.DirectorySeparatorChar)
            ? canonicalDirectory
            : canonicalDirectory + Path.DirectorySeparatorChar;

        return canonicalPath.StartsWith(prefix, StringComparison.Ordinal);
    }
}
