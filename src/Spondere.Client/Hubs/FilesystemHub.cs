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
    private readonly AttachmentStager _attachmentStager;

    public FilesystemHub(
        FileSystemBrowser fileSystemBrowser,
        IPathPicker pathPicker,
        FileContentReader fileContentReader,
        AttachmentStager attachmentStager)
    {
        _fileSystemBrowser = fileSystemBrowser;
        _pathPicker = pathPicker;
        _fileContentReader = fileContentReader;
        _attachmentStager = attachmentStager;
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
    /// <remarks>
    /// The dialog belongs to this machine's desktop; a browser on another machine is answered with Unavailable.
    /// When <paramref name="allowMultiple"/> is set, the dialog allows choosing more than one file and the result
    /// carries every chosen path.
    /// </remarks>
    public Task<PathPickResult> PickClientFile(string title, string startPath, bool allowMultiple = false)
    {
        if (!IsLocalBrowser())
        {
            return Task.FromResult(PathPickResult.Unavailable(
                "The browser is not on this machine, so its file dialog is not where you are looking."));
        }

        PathPickRequest request = new(
            title,
            string.IsNullOrWhiteSpace(startPath) ? null : startPath,
            PickMode.File,
            allowMultiple);

        return _pathPicker.PickAsync(request, Context.ConnectionAborted);
    }

    /// <summary>Classifies each path as a file, a directory, or unknown.</summary>
    /// <remarks>
    /// The chat paste handler uses this to keep folder paths as text while attaching files. Never fails: a path that
    /// cannot be checked comes back as unknown with a reason.
    /// </remarks>
    public Task<IReadOnlyList<PathClassification>> ClassifyPaths(IReadOnlyList<string> paths)
        => Task.FromResult(_fileSystemBrowser.ClassifyPaths(paths));

    /// <summary>Stages attachment bytes from this browser into this machine's temp directory.</summary>
    /// <remarks>
    /// Returns the staged file's absolute path, which the browser treats as an opaque attachment token, the same
    /// way it treats a path returned by the file picker. The bytes are staged as-is; the attachment pipeline
    /// re-reads, re-classifies, and re-checks them at send time.
    /// </remarks>
    /// <param name="fileName">The suggested file name. Used as a name only; any path portion is discarded.</param>
    /// <param name="contentType">The declared content type, e.g. "image/png".</param>
    /// <param name="bytes">The file bytes.</param>
    /// <returns>The staged path, or the reason staging failed. Never null.</returns>
    public Task<StagedAttachmentResult> StageAttachment(string fileName, string contentType, byte[] bytes)
        => _attachmentStager.StageAsync(fileName, contentType, bytes, Context.ConnectionAborted);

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
