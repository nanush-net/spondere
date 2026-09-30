namespace Spondere.Client.Configuration;

// Client configuration: where the Spondere server lives and which user
// this client acts as. Both values are read from appsettings (no env vars).
//
// NOTE: this is a minimal seam for the vertical slice. These values will
// move to dedicated settings files in a future step - do not grow this
// into a general settings surface here.
public sealed class ClientSettings
{
    public string ServerUrl { get; set; } = "http://localhost:9192";

    public string UserId { get; set; } = "default";

    public string CacheDir { get; set; } = Path.Combine(Path.GetTempPath(), "spondere-projection-cache");

    // Inference provider endpoint. Local provider for alpha (no auth).
    // API key handling deferred - local providers don't need it.
    public string ProviderEndpoint { get; set; } = "http://localhost:11434";
}
