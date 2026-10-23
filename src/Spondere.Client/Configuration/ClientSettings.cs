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
}
