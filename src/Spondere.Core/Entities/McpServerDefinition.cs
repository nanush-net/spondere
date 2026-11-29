using Spondere.Core.Config;

namespace Spondere.Core.Entities;

/// <summary>An MCP server registered with the client.</summary>
/// <remarks>
/// The transport selects how the server is reached. A stdio server carries its launch configuration in
/// <see cref="StartupConfig"/>; an HTTP server carries its base URL in <see cref="ServerUrl"/> and, when it
/// authenticates, its auth setup in <see cref="AuthConfig"/>. A disabled server stays in the store and is
/// skipped at startup.
/// </remarks>
public sealed record McpServerDefinition : ISpondereEntity
{
    /// <summary>The store-assigned entity id.</summary>
    public string Id { get; }

    /// <summary>The server's display name.</summary>
    public string Name { get; }

    /// <summary>The transport the server is reached over.</summary>
    public McpTransportType Transport { get; }

    /// <summary>The stdio launch configuration as raw JSON in the MCP standard command-and-arguments format.</summary>
    /// <value>Null when the transport is not <see cref="McpTransportType.Stdio"/>.</value>
    public string? StartupConfig { get; }

    /// <summary>The HTTP server's base URL.</summary>
    /// <value>Null when the transport is not <see cref="McpTransportType.Http"/>.</value>
    public string? ServerUrl { get; }

    /// <summary>The HTTP server's auth setup.</summary>
    /// <value>Null when the server needs no auth, or when the transport is not <see cref="McpTransportType.Http"/>.</value>
    public McpHttpAuthConfig? AuthConfig { get; }

    /// <summary>Whether the server is enabled and auto started at startup.</summary>
    /// <value>Disabled servers stay in the store and are skipped at startup.</value>
    public bool Enabled { get; }

    /// <summary>Creates an MCP server definition.</summary>
    /// <param name="id">Store-assigned entity id.</param>
    /// <param name="name">Display name.</param>
    /// <param name="transport">The transport the server is reached over.</param>
    /// <param name="startupConfig">The stdio launch configuration as raw JSON, or null for HTTP servers.</param>
    /// <param name="serverUrl">The HTTP server's base URL, or null for stdio servers.</param>
    /// <param name="authConfig">The HTTP server's auth setup, or null when the server needs no auth.</param>
    /// <param name="enabled">Whether the server is enabled.</param>
    public McpServerDefinition(
        string id,
        string name,
        McpTransportType transport,
        string? startupConfig = null,
        string? serverUrl = null,
        McpHttpAuthConfig? authConfig = null,
        bool enabled = true)
    {
        Id = id;
        Name = name;
        Transport = transport;
        StartupConfig = startupConfig;
        ServerUrl = serverUrl;
        AuthConfig = authConfig;
        Enabled = enabled;
    }
}
