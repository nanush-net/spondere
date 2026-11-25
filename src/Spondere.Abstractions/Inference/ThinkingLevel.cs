using System.Text.Json.Serialization;

namespace Spondere.Abstractions.Inference;

/// <summary>How much reasoning effort to request from the model.</summary>
/// <remarks>
/// Stored as the lowercase wire value the provider families accept. Each adapter maps the value onto its
/// provider's reasoning control; an unset value leaves the choice to the provider.
/// </remarks>
public enum ThinkingLevel
{
    /// <summary>Reasoning is explicitly disabled.</summary>
    [JsonStringEnumMemberName("none")]
    None,

    /// <summary>Minimal reasoning effort.</summary>
    [JsonStringEnumMemberName("low")]
    Low,

    /// <summary>Moderate reasoning effort.</summary>
    [JsonStringEnumMemberName("medium")]
    Medium,

    /// <summary>High reasoning effort.</summary>
    [JsonStringEnumMemberName("high")]
    High,

    /// <summary>Maximum reasoning effort. Adapters may map this onto the highest level the provider accepts.</summary>
    [JsonStringEnumMemberName("max")]
    Max,
}
