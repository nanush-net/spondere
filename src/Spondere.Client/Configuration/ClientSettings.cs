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

    /// <summary>The directory the projection cache is written to.</summary>
    public string CacheDir { get; set; } = Path.Combine(Path.GetTempPath(), "spondere-projection-cache");

    /// <summary>The file the server's certificate fingerprint is pinned in.</summary>
    /// <remarks>Absent until the first connection, which pins what it found.</remarks>
    public string ServerPinPath { get; set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".spondere", "certs", "server-pin.txt");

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
}
