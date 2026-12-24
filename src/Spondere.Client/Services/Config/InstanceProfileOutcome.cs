using Spondere.Client.Config;
using Spondere.Core.Entities;

namespace Spondere.Client.Services.Config;

/// <summary>The outcome of an instance profile update.</summary>
/// <remarks>Carries the entity for the hub to project onto the wire; the hub owns wire shapes.</remarks>
/// <param name="Success">True when the profile validated. The profile is saved either way.</param>
/// <param name="Instance">The saved instance, or null when the instance or its archetype could not be resolved.</param>
/// <param name="Issues">The issues found, or empty when the profile is valid.</param>
internal sealed record InstanceProfileOutcome(bool Success, Instance? Instance, IReadOnlyList<ConfigIssue> Issues)
{
    /// <summary>The profile validated and was saved.</summary>
    /// <param name="instance">The saved instance.</param>
    /// <returns>A successful outcome. Never null.</returns>
    public static InstanceProfileOutcome Valid(Instance instance) => new(true, instance, []);

    /// <summary>The profile was saved with validation issues.</summary>
    /// <param name="instance">The saved instance.</param>
    /// <param name="issues">The issues found.</param>
    /// <returns>An unsuccessful outcome carrying the issues. Never null.</returns>
    public static InstanceProfileOutcome Invalid(Instance instance, IReadOnlyList<ConfigIssue> issues) => new(false, instance, issues);

    /// <summary>The update saved nothing.</summary>
    /// <param name="issues">The issues found.</param>
    /// <returns>An unsuccessful outcome carrying no instance. Never null.</returns>
    public static InstanceProfileOutcome Unsaved(IReadOnlyList<ConfigIssue> issues) => new(false, null, issues);
}
