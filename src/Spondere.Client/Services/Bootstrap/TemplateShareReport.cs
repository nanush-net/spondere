namespace Spondere.Client.Services.Bootstrap;

/// <summary>One template bundle that failed to publish during the first-run share, and why.</summary>
/// <param name="Template">The template's display name, for the admin to find it in the catalog.</param>
/// <param name="Reason">Why the publish failed, as the server reported it or in the bootstrap's words.</param>
public sealed record TemplateShareFailure(string Template, string Reason);

/// <summary>Holds the template share failures from the last bootstrap run until an admin dismisses them.</summary>
/// <remarks>
/// The bootstrap runs at sign-in, often before any browser is connected, so its outcome cannot ride the live
/// push alone. This singleton is the pull-side fallback: a browser that connects later asks the hub for the
/// pending failures. A clean run clears the record; a failed run replaces it.
/// </remarks>
public sealed class TemplateShareReport
{
    private readonly object _gate = new();
    private IReadOnlyList<TemplateShareFailure> _failures = [];

    /// <summary>Replaces the pending failures. Pass an empty list to clear.</summary>
    /// <param name="failures">The failures from the latest share attempt, in template order.</param>
    internal void Set(IReadOnlyList<TemplateShareFailure> failures)
    {
        lock (_gate)
            _failures = failures;
    }

    /// <summary>The pending failures. An empty list when nothing is pending. Never null.</summary>
    internal IReadOnlyList<TemplateShareFailure> Current
    {
        get
        {
            lock (_gate)
                return _failures;
        }
    }

    /// <summary>Clears the pending failures.</summary>
    internal void Clear() => Set([]);
}
