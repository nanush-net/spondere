using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Spondere.Abstractions.Infrastructure;
using Spondere.Client.FileSystem;
using Spondere.Client.Policy;
using Spondere.Client.Services;
using Spondere.Client.Services.KnowledgeBase;
using Spondere.Core.Content;
using Spondere.Core.Entities;

namespace Spondere.Client.Hubs;

/// <summary>The hub the browser holds for a project's locations: path rules, knowledge base bindings, and the picker.</summary>
[Authorize]
public sealed class ProjectsHub : Hub
{
    private readonly PathPolicyStore _pathPolicyStore;
    private readonly KnowledgeBaseBindingService _knowledgeBaseBindingService;
    private readonly FileSystemBrowser _fileSystemBrowser;
    private readonly IPathPicker _pathPicker;
    private readonly Func<Guid?> _userIdProvider;

    public ProjectsHub(
        PathPolicyStore pathPolicyStore,
        KnowledgeBaseBindingService knowledgeBaseBindingService,
        FileSystemBrowser fileSystemBrowser,
        IPathPicker pathPicker,
        Func<Guid?> userIdProvider)
    {
        _pathPolicyStore = pathPolicyStore;
        _knowledgeBaseBindingService = knowledgeBaseBindingService;
        _fileSystemBrowser = fileSystemBrowser;
        _pathPicker = pathPicker;
        _userIdProvider = userIdProvider;
    }

    /// <summary>Lists a directory on this machine, by name and kind.</summary>
    public Task<DirectoryListing> BrowseClientDirectory(string path)
        => Task.FromResult(_fileSystemBrowser.ListDirectory(
            path.Length > 0 ? path : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)));

    /// <summary>Asks this machine for a folder, using the operating system's own dialog.</summary>
    /// <remarks>The dialog belongs to this machine's desktop; a browser on another machine is answered with Unavailable.</remarks>
    public Task<PathPickResult> PickClientFolder(string title, string startPath)
    {
        if (!IsLocalBrowser())
        {
            return Task.FromResult(PathPickResult.Unavailable(
                "The browser is not on this machine, so its folder dialog is not where you are looking."));
        }

        PathPickRequest request = new(
            title,
            string.IsNullOrWhiteSpace(startPath) ? null : startPath);

        return _pathPicker.PickAsync(request, Context.ConnectionAborted);
    }

    /// <summary>Reports whether the calling browser is on the machine this process runs on.</summary>
    private bool IsLocalBrowser()
    {
        string? address = Context.GetHttpContext()?.Connection.RemoteIpAddress?.ToString();

        if (address is null)
            return false;

        return System.Net.IPAddress.TryParse(address, out System.Net.IPAddress? parsed)
            && System.Net.IPAddress.IsLoopback(parsed);
    }

    /// <summary>Reads a project's filesystem rules from the policy folder.</summary>
    public Task<IReadOnlyList<PathRule>> GetPathRules(string projectId)
        => _pathPolicyStore.ReadRulesAsync(RequireUserId(), projectId, Context.ConnectionAborted);

    /// <summary>Replaces a project's filesystem rules as one atomic write.</summary>
    public Task WritePathRules(string projectId, IReadOnlyList<PathRule> rules)
        => _pathPolicyStore.WriteRulesAsync(RequireUserId(), projectId, rules, Context.ConnectionAborted);

    /// <summary>Adds one location to a knowledge base slot.</summary>
    public Task<KnowledgeBaseBindResult> AddKnowledgeBaseBinding(
        string projectId,
        string slotName,
        ComponentScope scope,
        string path,
        KnowledgeBaseBindingMode mode,
        bool includeSubfolders)
        => _knowledgeBaseBindingService.AddKnowledgeBaseBindingAsync(
            projectId, slotName, scope, path, mode, includeSubfolders, Context.ConnectionAborted);

    /// <summary>Removes one binding from a knowledge base slot.</summary>
    public Task<KnowledgeBaseBindResult> RemoveKnowledgeBaseBinding(
        string projectId,
        string slotName,
        ComponentScope scope,
        string path)
        => _knowledgeBaseBindingService.RemoveKnowledgeBaseBindingAsync(
            projectId, slotName, scope, path, Context.ConnectionAborted);

    /// <summary>Replaces one knowledge base binding's location, mode, and coverage.</summary>
    public Task<KnowledgeBaseBindResult> ReplaceKnowledgeBaseBinding(
        string projectId,
        string slotName,
        ComponentScope scope,
        string path,
        string newPath,
        KnowledgeBaseBindingMode mode,
        bool includeSubfolders)
        => _knowledgeBaseBindingService.ReplaceKnowledgeBaseBindingAsync(
            projectId, slotName, scope, path, newPath, mode, includeSubfolders, Context.ConnectionAborted);

    /// <summary>Adds an unbound knowledge base slot to a project.</summary>
    public Task<KnowledgeBaseBindResult> AddKnowledgeBaseSlot(string projectId, string slotName)
        => _knowledgeBaseBindingService.AddKnowledgeBaseSlotAsync(
            projectId, slotName, Context.ConnectionAborted);

    /// <summary>Renames a knowledge base slot, leaving its bindings in place.</summary>
    public Task<KnowledgeBaseBindResult> RenameKnowledgeBaseSlot(string projectId, string slotName, string newName)
        => _knowledgeBaseBindingService.RenameKnowledgeBaseSlotAsync(
            projectId, slotName, newName, Context.ConnectionAborted);

    /// <summary>Removes a knowledge base slot from a project, bindings and all.</summary>
    public Task<KnowledgeBaseBindResult> RemoveKnowledgeBaseSlot(string projectId, string slotName)
        => _knowledgeBaseBindingService.RemoveKnowledgeBaseSlotAsync(
            projectId, slotName, Context.ConnectionAborted);

    /// <summary>Reads the signed-in user's id, which keys the policy folder.</summary>
    /// <returns>The user id. Never null.</returns>
    /// <exception cref="InvalidOperationException">No user is signed in.</exception>
    private Guid RequireUserId()
        => _userIdProvider()
            ?? throw new InvalidOperationException("A project operation needs a signed-in user.");
}
