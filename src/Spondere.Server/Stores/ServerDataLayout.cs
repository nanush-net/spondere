namespace Spondere.Server.Stores;

/// <summary>Owns the server's on-disk layout.</summary>
/// <remarks>
/// Every directory path the server writes is built here, so the data directory has one definition rather than
/// one per store. A file name within a directory is built by the store that writes it. The layout resolves
/// paths and nothing else: a directory is created by whoever first writes into it.
/// <para>
/// Two scopes share the root. Installation-scope data - the certificates, the credential store, the pool
/// catalog, and the account files - belongs to this server and sits directly under the root. User-scope data
/// sits under the user's own directory, because every request is answered on behalf of the user its token
/// names.
/// </para>
/// </remarks>
internal sealed class ServerDataLayout
{
    private const string UsersFolderName = "users";
    private const string ArchetypesFolderName = "archetypes";
    private const string InstancesFolderName = "instances";
    private const string PromotedFolderName = "promoted";
    private const string EventStreamEntitiesFolderName = "event-stream-entities";
    private const string EventStreamTapesFolderName = "event-stream-tapes";
    private const string ContentFolderName = "content";
    private const string ProjectsFolderName = "projects";
    private const string McpServersFolderName = "mcp-servers";
    private const string McpToolsFolderName = "mcp-tools";
    private const string CertsFolderName = "certs";
    private const string SecretsFolderName = "secrets";
    private const string PoolsFolderName = "pools";
    private const string UsersFileName = "users.json";
    private const string AuthTokensFileName = "auth-tokens.json";
    private const string PairingTokensFileName = "pairing-tokens.json";
    private const string SequenceCursorFileName = "seq.cursor";
    private const string ArchiveFolderName = "archive";
    private const string DumpsFolderName = "dumps";
    private const string SharedFolderName = "shared";

    private readonly string _root;

    internal ServerDataLayout(string root)
    {
        _root = root;
    }

    /// <summary>The data root every path is built from.</summary>
    internal string Root => _root;

    /// <summary>Directory holding the server's certificate authority and its own sealing key.</summary>
    internal string CertsRoot => Path.Combine(_root, CertsFolderName);

    /// <summary>Directory holding the server-scope credential store.</summary>
    internal string SecretsRoot => Path.Combine(_root, SecretsFolderName);

    /// <summary>Directory holding the server-scope pool catalog.</summary>
    internal string PoolsRoot => Path.Combine(_root, PoolsFolderName);

    /// <summary>File holding the user records.</summary>
    internal string UsersFilePath => Path.Combine(_root, UsersFileName);

    /// <summary>File holding the issued auth tokens.</summary>
    internal string AuthTokensFilePath => Path.Combine(_root, AuthTokensFileName);

    /// <summary>File holding the issued pairing tokens.</summary>
    internal string PairingTokensFilePath => Path.Combine(_root, PairingTokensFileName);

    /// <summary>File holding the last minted sequence number.</summary>
    internal string SequenceCursorFilePath => Path.Combine(_root, SequenceCursorFileName);

    /// <summary>Gets a user's own directory.</summary>
    /// <param name="userId">Id of the user.</param>
    /// <returns>The user's directory. Never null.</returns>
    internal string UserRoot(string userId) => Path.Combine(_root, UsersFolderName, userId);

    /// <summary>Gets the directory holding a user's archetype entities.</summary>
    /// <param name="userId">Id of the user.</param>
    /// <returns>The user's archetype directory. Never null.</returns>
    internal string ArchetypesRoot(string userId) => Path.Combine(UserRoot(userId), ArchetypesFolderName);

    /// <summary>Gets the directory holding a user's instance entities.</summary>
    /// <param name="userId">Id of the user.</param>
    /// <returns>The user's instance directory. Never null.</returns>
    internal string InstancesRoot(string userId) => Path.Combine(UserRoot(userId), InstancesFolderName);

    /// <summary>Gets the directory holding a user's promotion entities.</summary>
    /// <param name="userId">Id of the user.</param>
    /// <returns>The user's promotion directory. Never null.</returns>
    internal string PromotedRoot(string userId) => Path.Combine(UserRoot(userId), PromotedFolderName);

    /// <summary>Gets the directory holding a user's event stream metadata entities.</summary>
    /// <param name="userId">Id of the user.</param>
    /// <returns>The user's event stream entity directory. Never null.</returns>
    internal string EventStreamEntitiesRoot(string userId) => Path.Combine(UserRoot(userId), EventStreamEntitiesFolderName);

    /// <summary>Gets the directory holding a user's event stream tapes.</summary>
    /// <param name="userId">Id of the user.</param>
    /// <returns>The user's event stream tape directory. Never null.</returns>
    internal string EventStreamTapesRoot(string userId) => Path.Combine(UserRoot(userId), EventStreamTapesFolderName);

    /// <summary>Gets the directory holding a user's content.</summary>
    /// <param name="userId">Id of the user.</param>
    /// <returns>The user's content directory. Never null.</returns>
    internal string ContentRoot(string userId) => Path.Combine(UserRoot(userId), ContentFolderName);

    /// <summary>Gets the directory holding a user's project entities.</summary>
    /// <param name="userId">Id of the user.</param>
    /// <returns>The user's project directory. Never null.</returns>
    internal string ProjectsRoot(string userId) => Path.Combine(UserRoot(userId), ProjectsFolderName);

    /// <summary>Gets the directory holding a user's MCP server definitions.</summary>
    /// <param name="userId">Id of the user.</param>
    /// <returns>The user's MCP server definition directory. Never null.</returns>
    internal string McpServersRoot(string userId) => Path.Combine(UserRoot(userId), McpServersFolderName);

    /// <summary>Gets the directory holding a user's MCP tool definitions.</summary>
    /// <param name="userId">Id of the user.</param>
    /// <returns>The user's MCP tool definition directory. Never null.</returns>
    internal string McpToolsRoot(string userId) => Path.Combine(UserRoot(userId), McpToolsFolderName);

    /// <summary>Directory holding diagnostic request-body dumps.</summary>
    internal string DumpsRoot => Path.Combine(_root, DumpsFolderName);

    /// <summary>Directory holding the entities published to the whole installation.</summary>
    internal string SharedRoot => Path.Combine(_root, SharedFolderName);

    /// <summary>Directory holding the shared archetype entities.</summary>
    internal string SharedArchetypesRoot => Path.Combine(SharedRoot, ArchetypesFolderName);

    /// <summary>Directory holding the shared instance entities.</summary>
    internal string SharedInstancesRoot => Path.Combine(SharedRoot, InstancesFolderName);

    /// <summary>Directory holding the archive mirror of the shared entities.</summary>
    internal string SharedArchiveRoot => Path.Combine(ArchiveRoot(), SharedFolderName);

    /// <summary>Directory holding the archived shared archetype entities.</summary>
    internal string ArchiveSharedArchetypesRoot => Path.Combine(SharedArchiveRoot, ArchetypesFolderName);

    /// <summary>Directory holding the archived shared instance entities.</summary>
    internal string ArchiveSharedInstancesRoot => Path.Combine(SharedArchiveRoot, InstancesFolderName);

    /// <summary>Gets the root of the archive.</summary>
    /// <remarks>
    /// The archive mirrors the live per-user structure exactly, keeping the <c>users</c> segment, so it is
    /// browsable with ordinary tools and a restore is a move back.
    /// </remarks>
    /// <returns>The archive root. Never null.</returns>
    internal string ArchiveRoot() => Path.Combine(_root, ArchiveFolderName);

    /// <summary>Gets the archive mirror of a user's own directory.</summary>
    /// <param name="userId">Id of the user.</param>
    /// <returns>The user's archive directory. Never null.</returns>
    internal string ArchiveUserRoot(string userId) => Path.Combine(ArchiveRoot(), UsersFolderName, userId);

    /// <summary>Gets the archive mirror of a user's archetype directory.</summary>
    /// <param name="userId">Id of the user.</param>
    /// <returns>The user's archived archetype directory. Never null.</returns>
    internal string ArchiveArchetypesRoot(string userId) => Path.Combine(ArchiveUserRoot(userId), ArchetypesFolderName);

    /// <summary>Gets the archive mirror of a user's instance directory.</summary>
    /// <param name="userId">Id of the user.</param>
    /// <returns>The user's archived instance directory. Never null.</returns>
    internal string ArchiveInstancesRoot(string userId) => Path.Combine(ArchiveUserRoot(userId), InstancesFolderName);

    /// <summary>Gets the archive mirror of a user's promotion directory.</summary>
    /// <param name="userId">Id of the user.</param>
    /// <returns>The user's archived promotion directory. Never null.</returns>
    internal string ArchivePromotedRoot(string userId) => Path.Combine(ArchiveUserRoot(userId), PromotedFolderName);

    /// <summary>Gets the archive mirror of a user's project directory.</summary>
    /// <param name="userId">Id of the user.</param>
    /// <returns>The user's archived project directory. Never null.</returns>
    internal string ArchiveProjectsRoot(string userId) => Path.Combine(ArchiveUserRoot(userId), ProjectsFolderName);

    /// <summary>Gets the archive mirror of a user's MCP server definition directory.</summary>
    /// <param name="userId">Id of the user.</param>
    /// <returns>The user's archived MCP server definition directory. Never null.</returns>
    internal string ArchiveMcpServersRoot(string userId) => Path.Combine(ArchiveUserRoot(userId), McpServersFolderName);

    /// <summary>Gets the archive mirror of a user's MCP tool definition directory.</summary>
    /// <param name="userId">Id of the user.</param>
    /// <returns>The user's archived MCP tool definition directory. Never null.</returns>
    internal string ArchiveMcpToolsRoot(string userId) => Path.Combine(ArchiveUserRoot(userId), McpToolsFolderName);

    /// <summary>Gets the archive mirror of a user's event stream entity directory.</summary>
    /// <param name="userId">Id of the user.</param>
    /// <returns>The user's archived event stream entity directory. Never null.</returns>
    internal string ArchiveEventStreamEntitiesRoot(string userId) =>
        Path.Combine(ArchiveUserRoot(userId), EventStreamEntitiesFolderName);

    /// <summary>Gets the archive mirror of a user's event stream tape directory.</summary>
    /// <param name="userId">Id of the user.</param>
    /// <returns>The user's archived event stream tape directory. Never null.</returns>
    internal string ArchiveEventStreamTapesRoot(string userId) =>
        Path.Combine(ArchiveUserRoot(userId), EventStreamTapesFolderName);

    /// <summary>Gets the archive mirror of a user's content directory.</summary>
    /// <param name="userId">Id of the user.</param>
    /// <returns>The user's archived content directory. Never null.</returns>
    internal string ArchiveContentRoot(string userId) => Path.Combine(ArchiveUserRoot(userId), ContentFolderName);
}
