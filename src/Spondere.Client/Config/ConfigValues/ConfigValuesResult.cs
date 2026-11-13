namespace Spondere.Client.Config;

/// <summary>The result of resolving a graph's config.</summary>
/// <remarks>
/// Carries the resolved config values and every issue resolution raised, such as a pool validation failure or a
/// missing pool context. A pool issue uses the same shape as a validation issue, because pool validation is
/// part of config validation.
/// </remarks>
public sealed record ConfigValuesResult
{
    /// <summary>The resolved config values.</summary>
    public ConfigValues ConfigValues { get; }

    /// <summary>The issues resolution raised.</summary>
    /// <value>Empty when every input resolved. Never null.</value>
    public IReadOnlyList<ConfigIssue> Issues { get; }

    /// <summary>Whether resolution raised any issue.</summary>
    public bool HasIssues => Issues.Count > 0;

    /// <summary>Creates a resolution result.</summary>
    /// <param name="configValues">The resolved config values.</param>
    /// <param name="issues">The issues resolution raised.</param>
    public ConfigValuesResult(ConfigValues configValues, IReadOnlyList<ConfigIssue> issues)
    {
        ConfigValues = configValues;
        Issues = issues;
    }
}
