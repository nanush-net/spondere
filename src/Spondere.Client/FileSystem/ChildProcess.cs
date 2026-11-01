using System.ComponentModel;
using System.Diagnostics;

namespace Spondere.Client.FileSystem;

/// <summary>The outcome of running a child process to completion.</summary>
/// <param name="ExitCode">The process's exit code, or null when it never ran.</param>
/// <param name="StandardOutput">Everything the process wrote to its standard output.</param>
/// <param name="StandardError">Everything the process wrote to its standard error.</param>
/// <param name="Missing">True when the executable does not exist on this machine.</param>
public sealed record ChildProcessResult(
    int? ExitCode,
    string StandardOutput,
    string StandardError,
    bool Missing);

/// <summary>Runs a child process and collects its output.</summary>
/// <remarks>
/// The dialog helpers on macOS and Linux are command-line tools, so both platform pickers need the same three
/// things: run a program, find out whether it exists, and read what it printed. Arguments go through
/// <see cref="ProcessStartInfo.ArgumentList"/> rather than a command-line string, so a path containing a space or a
/// quote reaches the tool as one argument and no shell ever parses it.
/// </remarks>
public static class ChildProcess
{
    /// <summary>Runs a program to completion and collects its output.</summary>
    /// <param name="fileName">The executable to run.</param>
    /// <param name="arguments">The arguments, one entry each.</param>
    /// <param name="cancellationToken">Cancels the run, killing the process.</param>
    /// <returns>The outcome. Never null.</returns>
    public static async Task<ChildProcessResult> RunAsync(
        string fileName,
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken)
    {
        ProcessStartInfo startInfo = new(fileName)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        foreach (string argument in arguments)
            startInfo.ArgumentList.Add(argument);

        using Process process = new() { StartInfo = startInfo };

        try
        {
            process.Start();
        }
        catch (Win32Exception)
        {
            // The executable is not on this machine. That is an expected outcome for a
            // dialog helper - a desktop may simply not ship the one we prefer.
            return new ChildProcessResult(null, string.Empty, string.Empty, Missing: true);
        }

        Task<string> standardOutput = process.StandardOutput.ReadToEndAsync(cancellationToken);
        Task<string> standardError = process.StandardError.ReadToEndAsync(cancellationToken);

        try
        {
            await process.WaitForExitAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            TryKill(process);
            throw;
        }

        return new ChildProcessResult(
            process.ExitCode,
            await standardOutput,
            await standardError,
            Missing: false);
    }

    /// <summary>Kills a process that is being abandoned, tolerating one that already exited.</summary>
    /// <param name="process">The process to kill.</param>
    private static void TryKill(Process process)
    {
        try
        {
            process.Kill(entireProcessTree: true);
        }
        catch (InvalidOperationException)
        {
            // It exited between the cancellation and the kill. Nothing to do.
        }
        catch (Win32Exception)
        {
            // The platform refused the kill because the process is already gone.
        }
    }
}
