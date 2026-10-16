namespace Spondere.Client.Configuration;

/// <summary>The client's configuration.</summary>
/// <remarks>
/// Both values are read from the application settings file. This is a minimal seam: the values move to
/// dedicated settings files in a later step, so this type does not grow into a general settings surface.
/// </remarks>
public sealed class ClientSettings
{
    /// <summary>The base URL of the Spondere server.</summary>
    public string ServerUrl { get; set; } = "http://localhost:9192";

    /// <summary>The id of the user this client acts as.</summary>
    public string UserId { get; set; } = "default";

    /// <summary>The directory the projection cache is written to.</summary>
    public string CacheDir { get; set; } = Path.Combine(Path.GetTempPath(), "spondere-projection-cache");

    /// <summary>The base URL of the inference provider endpoint.</summary>
    /// <value>A local provider endpoint. No authentication is configured; API key handling is not built.</value>
    public string ProviderEndpoint { get; set; } = "http://localhost:11434";
}
