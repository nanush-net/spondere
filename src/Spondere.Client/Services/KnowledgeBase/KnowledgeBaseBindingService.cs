using Spondere.Abstractions.Infrastructure;
using Spondere.Client.Configuration;
using Spondere.Client.Services.Entities;
using Spondere.Core.Entities;

namespace Spondere.Client.Services.KnowledgeBase;

/// <summary>Owns the knowledge base slot and bind flow.</summary>
/// <remarks>
/// A binding is the slot's own record of what it reads. Binding writes nothing but the project entity: the slot is
/// read through its own tool, read-only, so no filesystem access rule is created and the project's File Access
/// surface is not touched.
/// </remarks>
public sealed class KnowledgeBaseBindingService
{
    /// <summary>What a refused exclude says, so every surface reports it in the same words.</summary>
    private const string NotInIncludedFolderSet = "The path is not in any included folder set";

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
    private readonly ClientDataLayout _layout;

    /// <summary>Creates the service.</summary>
    /// <remarks>The constructor stays internal because the client's layout is internal; only this assembly composes the service.</remarks>
    /// <param name="entityService">The seam onto the project entity.</param>
    /// <param name="layout">The client's layout, which supplies the protected zones' locations.</param>
    internal KnowledgeBaseBindingService(EntityService entityService, ClientDataLayout layout)
    {
        _entityService = entityService;
        _layout = layout;
    }

    /// <summary>Adds one location to a slot.</summary>
    /// <param name="projectId">Id of the project holding the slot.</param>
    /// <param name="slotName">Name of the slot to bind the location to.</param>
    /// <param name="scope">The component the location resolves on.</param>
    /// <param name="path">The location to bind.</param>
    /// <param name="mode">Whether the location is included in the slot's content or excluded from it.</param>
    /// <param name="includeSubfolders">Whether the binding covers everything under the location.</param>
    /// <param name="cancellationToken">Cancels the reads and writes.</param>
    /// <returns>The outcome. Never null.</returns>
    public async Task<KnowledgeBaseBindResult> AddKnowledgeBaseBindingAsync(
        string projectId,
        string slotName,
        ComponentScope scope,
        string path,
        KnowledgeBaseBindingMode mode,
        bool includeSubfolders,
        CancellationToken cancellationToken)
    {
        Project? project = await _entityService.GetProjectAsync(projectId, cancellationToken);

        if (project is null)
            return KnowledgeBaseBindResult.Refused(NoSuchProject(projectId));

        KnowledgeBaseSlot? slot = FindSlot(project, slotName);

        if (slot is null)
            return KnowledgeBaseBindResult.Refused(NoSuchSlot(project, slotName));

        if (string.IsNullOrWhiteSpace(path))
            return KnowledgeBaseBindResult.Refused("A binding needs a path.");

        KnowledgeBaseBindResult? refusal = RefuseUnusablePath(scope, path, out string canonicalPath);

        if (refusal is not null)
            return refusal;

        if (slot.Bindings.Any(binding => binding.Scope == scope && binding.Path == canonicalPath))
            return KnowledgeBaseBindResult.Refused(
                $"The knowledge base '{slot.Name}' already binds '{canonicalPath}' in that scope.");

        if (mode == KnowledgeBaseBindingMode.Exclude && !IsCoveredByAnInclude(slot, scope, canonicalPath))
            return KnowledgeBaseBindResult.Refused(NotInIncludedFolderSet);

        KnowledgeBaseBinding added = new(scope, canonicalPath, mode, includeSubfolders);
        List<KnowledgeBaseSlot> slots = project.KnowledgeBaseSlots
            .Select(candidate => candidate.Name == slotName
                ? new KnowledgeBaseSlot(candidate.Name, [.. candidate.Bindings, added])
                : candidate)
            .ToList();

        await UpdateSlotsAsync(project, slots, cancellationToken);

        return KnowledgeBaseBindResult.Applied();
    }

    /// <summary>Replaces one binding's location, mode, and coverage, keeping the slot's other bindings.</summary>
    /// <remarks>
    /// The location is half of a binding's identity, so changing it is one write rather than a removal and an
    /// addition: a failure halfway through the pair would leave the slot holding neither. Passing the binding's
    /// current location as the new one changes only its mode and coverage.
    /// </remarks>
    /// <param name="projectId">Id of the project holding the slot.</param>
    /// <param name="slotName">Name of the slot holding the binding.</param>
    /// <param name="scope">The component the current location resolves on.</param>
    /// <param name="path">The bound location to replace.</param>
    /// <param name="newPath">The location to bind in its place.</param>
    /// <param name="mode">Whether the replacement is included in the slot's content or excluded from it.</param>
    /// <param name="includeSubfolders">Whether the replacement covers everything under the new location.</param>
    /// <param name="cancellationToken">Cancels the reads and the write.</param>
    /// <returns>The outcome. Never null.</returns>
    public async Task<KnowledgeBaseBindResult> ReplaceKnowledgeBaseBindingAsync(
        string projectId,
        string slotName,
        ComponentScope scope,
        string path,
        string newPath,
        KnowledgeBaseBindingMode mode,
        bool includeSubfolders,
        CancellationToken cancellationToken)
    {
        Project? project = await _entityService.GetProjectAsync(projectId, cancellationToken);

        if (project is null)
            return KnowledgeBaseBindResult.Refused(NoSuchProject(projectId));

        KnowledgeBaseSlot? slot = FindSlot(project, slotName);

        if (slot is null)
            return KnowledgeBaseBindResult.Refused(NoSuchSlot(project, slotName));

        if (!Binds(slot, scope, path))
            return KnowledgeBaseBindResult.Refused(
                $"The knowledge base '{slot.Name}' does not bind '{path}' in that scope.");

        if (string.IsNullOrWhiteSpace(newPath))
            return KnowledgeBaseBindResult.Refused("A binding needs a path.");

        KnowledgeBaseBindResult? refusal = RefuseUnusablePath(scope, newPath, out string canonicalPath);

        if (refusal is not null)
            return refusal;

        // The binding being replaced is not a conflict with itself, so a mode-only change passes.
        if (slot.Bindings.Any(binding =>
                binding.Scope == scope && binding.Path == canonicalPath && binding.Path != path))
            return KnowledgeBaseBindResult.Refused(
                $"The knowledge base '{slot.Name}' already binds '{canonicalPath}' in that scope.");

        if (mode == KnowledgeBaseBindingMode.Exclude
            && !IsCoveredByAnInclude(slot, scope, canonicalPath, ignoringPath: path))
            return KnowledgeBaseBindResult.Refused(NotInIncludedFolderSet);

        KnowledgeBaseBinding replaced = new(scope, canonicalPath, mode, includeSubfolders);
        List<KnowledgeBaseSlot> slots = project.KnowledgeBaseSlots
            .Select(candidate => candidate.Name == slotName
                ? new KnowledgeBaseSlot(
                    candidate.Name,
                    candidate.Bindings
                        .Select(binding => binding.Scope == scope && binding.Path == path ? replaced : binding)
                        .ToList())
                : candidate)
            .ToList();

        await UpdateSlotsAsync(project, slots, cancellationToken);

        return KnowledgeBaseBindResult.Applied();
    }

    /// <summary>Removes one binding from a slot.</summary>
    /// <remarks>Removing a binding removes only what the slot reads; nothing outside the slot changes.</remarks>
    /// <param name="projectId">Id of the project holding the slot.</param>
    /// <param name="slotName">Name of the slot holding the binding.</param>
    /// <param name="scope">The component the location resolves on.</param>
    /// <param name="path">The bound location to remove.</param>
    /// <param name="cancellationToken">Cancels the read and the write.</param>
    /// <returns>The outcome. Never null.</returns>
    public async Task<KnowledgeBaseBindResult> RemoveKnowledgeBaseBindingAsync(
        string projectId,
        string slotName,
        ComponentScope scope,
        string path,
        CancellationToken cancellationToken)
    {
        Project? project = await _entityService.GetProjectAsync(projectId, cancellationToken);

        if (project is null)
            return KnowledgeBaseBindResult.Refused(NoSuchProject(projectId));

        KnowledgeBaseSlot? slot = FindSlot(project, slotName);

        if (slot is null)
            return KnowledgeBaseBindResult.Refused(NoSuchSlot(project, slotName));

        if (!Binds(slot, scope, path))
            return KnowledgeBaseBindResult.Refused(
                $"The knowledge base '{slot.Name}' does not bind '{path}' in that scope.");

        List<KnowledgeBaseSlot> slots = project.KnowledgeBaseSlots
            .Select(candidate => candidate.Name == slotName
                ? new KnowledgeBaseSlot(
                    candidate.Name,
                    candidate.Bindings.Where(binding => binding.Scope != scope || binding.Path != path).ToList())
                : candidate)
            .ToList();

        await UpdateSlotsAsync(project, slots, cancellationToken);

        return KnowledgeBaseBindResult.Applied();
    }

    /// <summary>Adds an unbound slot to a project.</summary>
    /// <param name="projectId">Id of the project the slot joins.</param>
    /// <param name="slotName">Name of the slot to add.</param>
    /// <param name="cancellationToken">Cancels the read and the write.</param>
    /// <returns>The outcome. Never null.</returns>
    public async Task<KnowledgeBaseBindResult> AddKnowledgeBaseSlotAsync(
        string projectId,
        string slotName,
        CancellationToken cancellationToken)
    {
        Project? project = await _entityService.GetProjectAsync(projectId, cancellationToken);

        if (project is null)
            return KnowledgeBaseBindResult.Refused(NoSuchProject(projectId));

        if (string.IsNullOrWhiteSpace(slotName))
            return KnowledgeBaseBindResult.Refused("A knowledge base slot needs a name.");

        if (FindSlot(project, slotName) is not null)
            return KnowledgeBaseBindResult.Refused(
                $"Project '{project.Name}' already has a knowledge base slot named '{slotName}'.");

        List<KnowledgeBaseSlot> slots = [.. project.KnowledgeBaseSlots, new KnowledgeBaseSlot(slotName, [])];

        await UpdateSlotsAsync(project, slots, cancellationToken);

        return KnowledgeBaseBindResult.Applied();
    }

    /// <summary>Renames a slot, leaving its bindings in place.</summary>
    /// <remarks>
    /// The name is the slot's identity within the project, so a rename onto a name another slot holds is refused
    /// rather than leaving two slots the user cannot tell apart.
    /// </remarks>
    /// <param name="projectId">Id of the project holding the slot.</param>
    /// <param name="slotName">Current name of the slot.</param>
    /// <param name="newName">The name to give the slot.</param>
    /// <param name="cancellationToken">Cancels the read and the write.</param>
    /// <returns>The outcome. Never null.</returns>
    public async Task<KnowledgeBaseBindResult> RenameKnowledgeBaseSlotAsync(
        string projectId,
        string slotName,
        string newName,
        CancellationToken cancellationToken)
    {
        Project? project = await _entityService.GetProjectAsync(projectId, cancellationToken);

        if (project is null)
            return KnowledgeBaseBindResult.Refused(NoSuchProject(projectId));

        if (FindSlot(project, slotName) is null)
            return KnowledgeBaseBindResult.Refused(NoSuchSlot(project, slotName));

        if (string.IsNullOrWhiteSpace(newName))
            return KnowledgeBaseBindResult.Refused("A knowledge base slot needs a name.");

        if (FindSlot(project, newName) is not null)
            return KnowledgeBaseBindResult.Refused(
                $"Project '{project.Name}' already has a knowledge base slot named '{newName}'.");

        List<KnowledgeBaseSlot> slots = project.KnowledgeBaseSlots
            .Select(slot => slot.Name == slotName ? new KnowledgeBaseSlot(newName, slot.Bindings) : slot)
            .ToList();

        await UpdateSlotsAsync(project, slots, cancellationToken);

        return KnowledgeBaseBindResult.Applied();
    }

    /// <summary>Removes a slot from a project, bindings and all.</summary>
    /// <remarks>Removing a slot removes only what the slot read; nothing outside the slot changes.</remarks>
    /// <param name="projectId">Id of the project holding the slot.</param>
    /// <param name="slotName">Name of the slot to remove.</param>
    /// <param name="cancellationToken">Cancels the read and the write.</param>
    /// <returns>The outcome. Never null.</returns>
    public async Task<KnowledgeBaseBindResult> RemoveKnowledgeBaseSlotAsync(
        string projectId,
        string slotName,
        CancellationToken cancellationToken)
    {
        Project? project = await _entityService.GetProjectAsync(projectId, cancellationToken);

        if (project is null)
            return KnowledgeBaseBindResult.Refused(NoSuchProject(projectId));

        if (FindSlot(project, slotName) is null)
            return KnowledgeBaseBindResult.Refused(NoSuchSlot(project, slotName));

        List<KnowledgeBaseSlot> slots = project.KnowledgeBaseSlots
            .Where(slot => slot.Name != slotName)
            .ToList();

        await UpdateSlotsAsync(project, slots, cancellationToken);

        return KnowledgeBaseBindResult.Applied();
    }

    /// <summary>Writes a project's slots back through the one project-mutation path.</summary>
    /// <remarks>Every slot edit rebuilds the project from its unchanged fields plus the new slot list.</remarks>
    /// <param name="project">The project as it was read.</param>
    /// <param name="slots">The slots to store.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    private async Task UpdateSlotsAsync(
        Project project,
        IReadOnlyList<KnowledgeBaseSlot> slots,
        CancellationToken cancellationToken)
    {
        Project updated = new(project.Id, project.Name, project.Directives, project.BlackboardPath, slots);
        await _entityService.UpdateProjectAsync(updated, cancellationToken);
    }

    /// <summary>Finds a project's slot by name.</summary>
    /// <param name="project">The project to search.</param>
    /// <param name="slotName">The name to find.</param>
    /// <returns>The slot, or null when the project holds no slot by that name.</returns>
    private static KnowledgeBaseSlot? FindSlot(Project project, string slotName) =>
        project.KnowledgeBaseSlots.FirstOrDefault(slot => slot.Name == slotName);

    /// <summary>Reports whether a slot binds a location in a scope.</summary>
    /// <param name="slot">The slot to search.</param>
    /// <param name="scope">The component the location resolves on.</param>
    /// <param name="path">The location to find.</param>
    /// <returns>True when the slot holds a binding for that location in that scope.</returns>
    private static bool Binds(KnowledgeBaseSlot slot, ComponentScope scope, string path) =>
        slot.Bindings.Any(binding => binding.Scope == scope && binding.Path == path);

    /// <summary>What a lookup says when the project does not exist.</summary>
    /// <param name="projectId">Id that was asked for.</param>
    /// <returns>The refusal message. Never null.</returns>
    private static string NoSuchProject(string projectId) => $"Project '{projectId}' was not found.";

    /// <summary>What a lookup says when the project holds no slot by that name.</summary>
    /// <param name="project">The project that was read.</param>
    /// <param name="slotName">Name that was asked for.</param>
    /// <returns>The refusal message. Never null.</returns>
    private static string NoSuchSlot(Project project, string slotName) =>
        $"Project '{project.Name}' has no knowledge base slot named '{slotName}'.";

    /// <summary>Canonicalizes a location and refuses it when this machine must not bind it.</summary>
    /// <remarks>
    /// A server location is not this machine's filesystem, so neither the canonicalization nor the credential
    /// check applies to it; the path is taken as the user gave it.
    /// </remarks>
    /// <param name="scope">The component the location resolves on.</param>
    /// <param name="path">The location to check.</param>
    /// <param name="canonicalPath">The location as it will be stored.</param>
    /// <returns>The refusal, or null when the location may be bound.</returns>
    private KnowledgeBaseBindResult? RefuseUnusablePath(ComponentScope scope, string path, out string canonicalPath)
    {
        canonicalPath = scope == ComponentScope.Local ? Path.GetFullPath(path) : path;

        if (scope != ComponentScope.Local || !IsSensitivePath(canonicalPath))
            return null;

        return KnowledgeBaseBindResult.Refused(
            $"'{canonicalPath}' is a protected or credential location and cannot be bound.");
    }

    /// <summary>Reports whether an included location covers the path, so excluding it means something.</summary>
    /// <param name="slot">The slot holding the bindings.</param>
    /// <param name="scope">The component the excluded location resolves on.</param>
    /// <param name="canonicalPath">The location to exclude.</param>
    /// <param name="ignoringPath">A location to leave out of the answer, or null when none is being replaced.</param>
    /// <returns>True when an included location covers the path.</returns>
    private static bool IsCoveredByAnInclude(
        KnowledgeBaseSlot slot,
        ComponentScope scope,
        string canonicalPath,
        string? ignoringPath = null)
    {
        return slot.Bindings.Any(binding =>
            binding.Scope == scope
            && binding.Mode == KnowledgeBaseBindingMode.Include
            && binding.IncludeSubfolders
            && binding.Path != ignoringPath
            && IsWithin(canonicalPath, binding.Path));
    }

    /// <summary>Reports whether a path names a protected or credential location.</summary>
    /// <remarks>
    /// A config-time check on what a binding may name, not an access permission. It refuses the client's own
    /// protected zones and the operating system's credential locations, so a binding cannot pull the user's secrets
    /// into a knowledge base.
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

        foreach (string root in OsCredentialRoots(profileDirectory))
        {
            if (IsWithin(canonicalPath, root))
                return true;
        }

        // A dotenv file is a credential file wherever it sits, so the name is checked rather than the directory.
        string fileName = Path.GetFileName(canonicalPath);

        return fileName.Equals(".env", StringComparison.OrdinalIgnoreCase)
            || fileName.StartsWith(".env.", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Lists the config roots the operating system itself defines.</summary>
    /// <remarks>
    /// The roots cover application config on every platform rather than a hand-picked list of credential folders,
    /// which goes stale as tools move their stores. Each root is resolved at run time, so no absolute path enters
    /// the code. One flat list serves every platform: a name the running platform does not use matches no path on
    /// it, so no per-platform branch is needed.
    /// </remarks>
    /// <param name="profileDirectory">The user's profile directory, resolved at run time.</param>
    /// <returns>The config roots. Never null.</returns>
    private static IReadOnlyList<string> OsCredentialRoots(string profileDirectory)
    {
        List<string> roots = [];

        // An empty answer means the platform defines no such folder. An empty entry would canonicalize to the
        // current directory and refuse everything under it.
        string applicationData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);

        if (applicationData.Length > 0)
            roots.Add(applicationData);

        roots.Add(Path.Combine(profileDirectory, "Library", "Application Support"));
        roots.Add(Path.Combine(profileDirectory, "Library", "Preferences"));

        string configHome = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME") ?? string.Empty;
        roots.Add(configHome.Length > 0 ? configHome : Path.Combine(profileDirectory, ".config"));

        return roots;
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
