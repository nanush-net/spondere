using System.Text.Json.Serialization;

namespace Spondere.Inference;

/// <summary>How a provider model probe ended.</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ModelListOutcome
{
    /// <summary>The provider answered with a parseable model list.</summary>
    Ok,

    /// <summary>The provider refused the credential (HTTP 401 or 403).</summary>
    Unauthorized,

    /// <summary>No candidate list endpoint exists on the provider, or the provider's response could not be used.</summary>
    NotFound,

    /// <summary>The provider could not be reached at all.</summary>
    Unreachable,

    /// <summary>Anything not covered by the other outcomes, including a failure on this side.</summary>
    Unexpected
}
