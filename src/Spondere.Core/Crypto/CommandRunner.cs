using System.Diagnostics;

namespace Spondere.Core.Crypto;

/// <summary>Runs an external command and reports how it ended.</summary>
/// <remarks>
/// A command launched through the OS shell hands its lifetime to the shell, so nothing about its exit can be
/// observed. Those commands are launched, not awaited - the platform's own prompt is the user's answer.
/// </remarks>
internal static class CommandRunner
{
    /// <summary>Runs a command to completion and captures its error output.</summary>
    /// <param name="startInfo">The command to run. Must not be launched through the shell.</param>
    /// <param name="cancellationToken">Cancels the wait for the command.</param>
    /// <returns>The command's outcome. Never null.</returns>
    /// <exception cref="InvalidOperationException">The command could not be started, or the start info requests a shell launch.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is signalled.</exception>
    internal static async Task<CommandResult> RunAsync(ProcessStartInfo startInfo, CancellationToken cancellationToken)
    {
        if (startInfo.UseShellExecute)
            throw new InvalidOperationException(
                $"'{startInfo.FileName}' must be launched, not run: a shell launch reports no exit code.");

        startInfo.RedirectStandardError = true;
        startInfo.RedirectStandardOutput = true;

        using Process process = Process.Start(startInfo)
            ?? throw new InvalidOperationException($"The command '{startInfo.FileName}' could not be started.");

        // Both pipes are drained concurrently: reading one to its end first deadlocks when the
        // other fills its buffer.
        Task<string> errorRead = process.StandardError.ReadToEndAsync(cancellationToken);
        string output = await process.StandardOutput.ReadToEndAsync(cancellationToken);
        string errorOutput = await errorRead;

        await process.WaitForExitAsync(cancellationToken);

        return new CommandResult(process.ExitCode, output, errorOutput);
    }

    /// <summary>Launches a command through the OS shell and waits for the shell to release it.</summary>
    /// <remarks>Used for the platforms whose elevation prompt needs a desktop session, where the shell carries the request.</remarks>
    /// <param name="startInfo">The command to launch. Must request a shell launch.</param>
    /// <param name="cancellationToken">Cancels the wait.</param>
    /// <exception cref="InvalidOperationException">The command could not be started, or the start info does not request a shell launch.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> is signalled.</exception>
    internal static async Task LaunchAsync(ProcessStartInfo startInfo, CancellationToken cancellationToken)
    {
        if (!startInfo.UseShellExecute)
            throw new InvalidOperationException(
                $"'{startInfo.FileName}' must be run, not launched: only a shell launch needs no exit code.");

        using Process process = Process.Start(startInfo)
            ?? throw new InvalidOperationException($"The command '{startInfo.FileName}' could not be started.");

        await process.WaitForExitAsync(cancellationToken);
    }
}

/// <summary>How one external command ended.</summary>
internal sealed class CommandResult
{
    internal CommandResult(int exitCode, string output, string errorOutput)
    {
        ExitCode = exitCode;
        Output = output;
        ErrorOutput = errorOutput;
    }

    /// <summary>The command's exit code.</summary>
    internal int ExitCode { get; }

    /// <summary>The command's standard output, empty when the command wrote none.</summary>
    internal string Output { get; }

    /// <summary>The command's error output, empty when the command wrote none.</summary>
    internal string ErrorOutput { get; }

    /// <summary>Whether the command reported success.</summary>
    internal bool Succeeded => ExitCode == 0;
}
