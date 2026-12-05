namespace Spondere.Client.Configuration;

/// <summary>The client's configuration.</summary>
/// <remarks>
/// These values are read from the application settings file. This is a minimal seam: the values move to
/// dedicated settings files in a later step, so this type does not grow into a general settings surface.
/// Inference endpoints are not configuration: they are pool entries, and a request's model reference names the
/// endpoint it dispatches to. The user this client acts as is not configuration either - it comes from the
/// session, because a configured default would be an identity the server never authenticated.
/// </remarks>
public sealed class ClientSettings
{
    /// <summary>The base URL of the Spondere server.</summary>
    public string ServerUrl { get; set; } = "https://localhost:9192";

    /// <summary>Whether the user's path rules govern network filesystems rather than the gate refusing them.</summary>
    /// <remarks>
    /// False: the gate classifies every path, and a path on a network filesystem is refused. True: no classification
    /// runs, and a network path is governed by the project's path rules like any other path.
    /// <para>
    /// Flippable without a rebuild. A network path is never permitted by the flag alone: with the flag on, the path
    /// still needs a rule that permits it.
    /// </para>
    /// </remarks>
    public bool AllowNetworkPaths { get; set; }

    /// <summary>Whether the client refuses to publish its browser listener beyond this machine.</summary>
    /// <remarks>
    /// The browser hop carries no TLS, because it never crosses a network: the browser runs on this machine and
    /// reaches a loopback address. Setting this to false accepts serving the UI in the clear to another device -
    /// a phone on the same home network, for instance - which is the operator's decision to make, not a default.
    /// <para>
    /// Enforced on the listener's own address, so it applies to the interface the client binds rather than to who
    /// calls. A loopback address is <c>localhost</c>, <c>127.0.0.0/8</c>, or <c>[::1]</c> - the addresses that
    /// resolve to this machine only. A wildcard host (<c>*</c> or <c>+</c>) and any routable address are refused.
    /// </para>
    /// </remarks>
    public bool EnforceLoopback { get; set; } = true;

    /// <summary>Whether delete operations move files to the trash directory instead of permanently deleting them.</summary>
    public bool MoveToTrash { get; set; }

    /// <summary>The maximum number of matches the search_filesystem and search_text tools return.</summary>
    /// <remarks>
    /// Caps the total matched entries across all files and directories. When the limit is reached, the tools
    /// append a message advising a more specific query or narrower path.
    /// </remarks>
    public int MaxSearchResults { get; set; } = 50;

    /// <summary>The maximum number of matched lines the search_text tool returns from a single file.</summary>
    /// <remarks>
    /// Applies only when the search path is a directory. When the limit is reached for a file, the tool stops
    /// collecting matches from that file, appends "(file truncated, N total matches)", and continues to the
    /// next file. When the search path is a single file, this cap is not applied; MaxSearchResults bounds the
    /// output instead, because the caller pointed at that file directly.
    /// </remarks>
    public int MaxMatchesPerFile { get; set; } = 10;

    /// <summary>The number of characters the search_text tool shows on each side of the first match in a line.</summary>
    /// <remarks>
    /// Lines longer than the match plus this window on each side are truncated. An ellipsis is prepended when
    /// the start of the line is cut and appended when the end is cut.
    /// </remarks>
    public int SearchMatchWindow { get; set; } = 30;

    /// <summary>The maximum file size in bytes the replace_text tool will read and rewrite.</summary>
    /// <remarks>
    /// Files above this size are rejected before any read happens. The cap exists because the tool holds
    /// the file's bytes and its decoded text in memory at once; at this size that peak stays bounded.
    /// </remarks>
    public int ReplaceTextMaxFileSizeBytes { get; set; } = 10 * 1024 * 1024;

    /// <summary>Whether the read_text_file tool prefixes each output line with its 1-based line number in the file.</summary>
    public bool ReadTextFileIncludeLineNumbers { get; set; } = false;

    /// <summary>The directory delete operations move files and directories to when MoveToTrash is on.</summary>
    /// <remarks>
    /// The trash is a system location, not a user document store. Defaults to a directory under the operating
    /// system's temporary path; an operator relocates it here.
    /// </remarks>
    public string TrashDir { get; set; } = Path.Combine(Path.GetTempPath(), "spondere-trash");

    /// <summary>The number of seconds the client waits for an MCP server to respond to a tool call before giving up.</summary>
    /// <remarks>
    /// A tool call that receives no response within this window fails with a structured error rather than hanging
    /// indefinitely. The timeout covers the full round-trip: writing the request, the server executing the tool,
    /// and reading the response. A server that responds within the window succeeds regardless of how long the
    /// underlying command takes.
    /// </remarks>
    public int McpToolCallTimeoutSeconds { get; set; } = 120;

    /// <summary>Whether the client opens the OS default browser to the UI on start.</summary>
    /// <remarks>
    /// On in published binaries so the user sees the UI without a manual step. Off in dev to avoid
    /// opening a browser on every rebuild cycle.
    /// </remarks>
    public bool OpenBrowserOnStart { get; set; } = false;

    /// <summary>The maximum number of entries the in-memory content cache holds.</summary>
    /// <remarks>Pinned entries evict last, but the cap always holds: under pressure, the oldest pinned entry is evicted rather than exceed the limit.</remarks>
    public int MaxContentCacheMemoryEntries { get; set; } = 500;

    /// <summary>The maximum total bytes the in-memory content cache holds.</summary>
    /// <remarks>
    /// The entry count does not bound memory on its own: a handful of long responses exceed a sane memory budget
    /// while staying well under the count. Bytes and count are enforced together, and the oldest pinned entry is
    /// evicted rather than exceed either limit.
    /// </remarks>
    public long MaxContentCacheMemoryBytes { get; set; } = 128 * 1024 * 1024;

    /// <summary>The maximum size in bytes of one attachment the client reads at intake.</summary>
    /// <remarks>
    /// Files above this size are refused before any read happens. An attachment is held in memory, stored in
    /// the content store, and emitted with its event, so the cap bounds all three.
    /// </remarks>
    public int MaxAttachmentFileSizeBytes { get; set; } = 5 * 1024 * 1024;

    /// <summary>The maximum length in pixels of an image attachment's longest side.</summary>
    /// <remarks>
    /// An image whose longest side exceeds this value is scaled down at intake, preserving its aspect ratio. The
    /// stored content, the browser's preview, and the request the model receives all carry the smaller image.
    /// 0 disables the scaling.
    /// </remarks>
    public int AttachmentImageMaxDimension { get; set; } = 1568;

    /// <summary>Whether image attachments are re-encoded as JPEG at intake.</summary>
    /// <remarks>
    /// On: every image attachment is encoded as JPEG at <see cref="AttachmentImageJpegQuality"/>, and a transparent
    /// pixel is flattened onto black, because the JPEG format carries no alpha channel.
    /// Off: an image that needs no scaling keeps its original bytes and format, and a scaled image is encoded in its
    /// own format.
    /// </remarks>
    public bool AttachmentImageCompressToJpeg { get; set; } = true;

    /// <summary>The JPEG quality used when an image attachment is encoded as JPEG.</summary>
    /// <remarks>
    /// 1-100; a value outside the range is clamped. Ignored when <see cref="AttachmentImageCompressToJpeg"/> is off.
    /// </remarks>
    public int AttachmentImageJpegQuality { get; set; } = 85;
}
