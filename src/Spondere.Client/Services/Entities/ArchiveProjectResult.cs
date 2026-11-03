namespace Spondere.Client.Services.Entities;

/// <summary>The outcome of a project archive request.</summary>
/// <remarks>
/// An archive is refused while any stream under the project has a run in flight, and the refusal names the
/// running streams and the resolution, because the user has to stop them first. The names travel in the data
/// model so every surface renders the same reason.
/// </remarks>
public sealed record ArchiveProjectResult
{
    /// <summary>What the request did.</summary>
    public ArchiveProjectStatus Status { get; }

    /// <summary>The streams that stopped the archive.</summary>
    /// <value>Set when the status is Blocked; empty otherwise. Never null.</value>
    public IReadOnlyList<string> RunningStreamNames { get; }

    private ArchiveProjectResult(ArchiveProjectStatus status, IReadOnlyList<string> runningStreamNames)
    {
        Status = status;
        RunningStreamNames = runningStreamNames;
    }

    /// <summary>A project that was archived.</summary>
    /// <returns>The result. Never null.</returns>
    public static ArchiveProjectResult Archived() => new(ArchiveProjectStatus.Archived, []);

    /// <summary>A project that was not archived because a run is in flight under it.</summary>
    /// <param name="runningStreamNames">Names of the streams with a run in flight.</param>
    /// <returns>The result. Never null.</returns>
    public static ArchiveProjectResult Blocked(IReadOnlyList<string> runningStreamNames) =>
        new(ArchiveProjectStatus.Blocked, runningStreamNames);

    /// <summary>A project that no longer exists, as a concurrent archive leaves it.</summary>
    /// <returns>The result. Never null.</returns>
    public static ArchiveProjectResult Missing() => new(ArchiveProjectStatus.Missing, []);
}

/// <summary>What a project archive request did.</summary>
public enum ArchiveProjectStatus
{
    /// <summary>The project and everything depending on it were archived.</summary>
    Archived,

    /// <summary>A run is in flight under the project, so nothing was archived.</summary>
    Blocked,

    /// <summary>The project did not exist.</summary>
    Missing
}
