using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Spondere.Client.FileSystem;

namespace Spondere.Client.Hubs;

/// <summary>The hub the browser holds for a project's machine-facing surfaces: the folder picker and the directory listing.</summary>
[Authorize]
public sealed class ProjectsHub : Hub
{
    private readonly FileSystemBrowser _fileSystemBrowser;
    private readonly IPathPicker _pathPicker;

    public ProjectsHub(
        FileSystemBrowser fileSystemBrowser,
        IPathPicker pathPicker)
    {
        _fileSystemBrowser = fileSystemBrowser;
        _pathPicker = pathPicker;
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

    /// <summary>Asks this machine for a file, using the operating system's own dialog.</summary>
    /// <remarks>The dialog belongs to this machine's desktop; a browser on another machine is answered with Unavailable.</remarks>
    public Task<PathPickResult> PickClientFile(string title, string startPath)
    {
        if (!IsLocalBrowser())
        {
            return Task.FromResult(PathPickResult.Unavailable(
                "The browser is not on this machine, so its file dialog is not where you are looking."));
        }

        PathPickRequest request = new(
            title,
            string.IsNullOrWhiteSpace(startPath) ? null : startPath,
            PickMode.File);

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
}
