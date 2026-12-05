using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Spondere.Client.FileSystem;

namespace Spondere.Client.Hubs;

/// <summary>The hub the browser holds for this machine's filesystem surfaces: the dialogs, the directory listing, and file previews.</summary>
/// <remarks>
/// The surfaces are filesystem concerns, not project concerns: a project's folder picker and the chat input's
/// attachment picker ask this machine the same question.
/// </remarks>
[Authorize]
public sealed class FilesystemHub : Hub
{
    private readonly FileSystemBrowser _fileSystemBrowser;
    private readonly IPathPicker _pathPicker;
    private readonly FileContentReader _fileContentReader;

    public FilesystemHub(
        FileSystemBrowser fileSystemBrowser,
        IPathPicker pathPicker,
        FileContentReader fileContentReader)
    {
        _fileSystemBrowser = fileSystemBrowser;
        _pathPicker = pathPicker;
        _fileContentReader = fileContentReader;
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

    /// <summary>Gets a display preview of a file on this machine.</summary>
    /// <remarks>
    /// The preview reuses the attachment read path, so it carries the same format support, the same size cap, and the
    /// same image optimization: an image preview shows the bytes that would be sent to the model.
    /// </remarks>
    /// <param name="path">Path of the file to preview.</param>
    /// <returns>The preview, or the reason it could not be produced. Never null.</returns>
    public Task<FilePreviewResult> GetFilePreview(string path)
        => _fileContentReader.GetPreviewAsync(path, Context.ConnectionAborted);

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
