namespace Spondere.Abstractions.Capabilities.Interfaces;

/// <summary>Spawns child processes from tool code.</summary>
/// <remarks>
/// Declared as a capability on a node's descriptor.
/// The command's policy check lands with the command evaluator.
/// </remarks>
public interface ICommandAccess : IToolCapability
{
    /// <summary>Spawns a command and collects its output.</summary>
    /// <param name="command">The executable to run.</param>
    /// <param name="arguments">The arguments, one entry each.</param>
    /// <param name="workingDirectory">The child's working directory, or null to inherit the caller's.</param>
    /// <param name="environmentAllowlist">Environment variable names the child inherits, or null to inherit the caller's full environment.</param>
    /// <param name="cancellationToken">Cancels the run, killing the process tree.</param>
    /// <returns>The run's outcome.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is signalled.</exception>
    Task<CommandSpawnResult> SpawnAsync(
        string command,
        IReadOnlyList<string> arguments,
        string? workingDirectory,
        IReadOnlyList<string>? environmentAllowlist,
        CancellationToken cancellationToken = default);
}

/// <summary>The outcome of running a child command.</summary>
public sealed record CommandSpawnResult
{
    /// <summary>The process's exit code, or null when it never ran.</summary>
    public required int? ExitCode { get; init; }

    /// <summary>Everything the process wrote to its standard output.</summary>
    public required string StandardOutput { get; init; }

    /// <summary>Everything the process wrote to its standard error.</summary>
    public required string StandardError { get; init; }

    /// <summary>True when the executable does not exist on this machine.</summary>
    public required bool Missing { get; init; }
}
