using System.Diagnostics;
using System.Text.RegularExpressions;
using Spondere.Abstractions.Tools;

namespace Spondere.Tools;

/// <summary>
/// Runs a build child process and hands back its outcome with the output captured.
/// </summary>
/// <remarks>
/// Quick and dirty by design: no capability, no gate involvement; the tool-level gate still applies to the
/// call. To be rewritten when the command execution pipeline (capability and command policy) lands.
/// Arguments are always passed via <see cref="ProcessStartInfo.ArgumentList"/> with no shell, so no input is ever parsed by a shell.
/// Output is never truncated: filtering, when it happens, is the caller's job.
/// </remarks>
internal static class BuildProcessRunner
{
    private static readonly TimeSpan Timeout = TimeSpan.FromMinutes(5);

    private static readonly Regex ErrorLinePattern = new("error|err!", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly TimeSpan KillDrainTimeout = TimeSpan.FromSeconds(5);

    /// <summary>Runs the process to completion or timeout.</summary>
    public static async Task<BuildProcessOutcome> RunAsync(
        string fileName,
        IReadOnlyList<string> arguments,
        string workingDirectory,
        CancellationToken cancellationToken)
    {
        ProcessStartInfo startInfo = new(fileName)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = workingDirectory
        };

        foreach (string argument in arguments)
            startInfo.ArgumentList.Add(argument);

        using Process process = new() { StartInfo = startInfo };

        try
        {
            process.Start();
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return BuildProcessOutcome.ExecutableNotFound(fileName);
        }

        Task<string> standardOutput = process.StandardOutput.ReadToEndAsync();
        Task<string> standardError = process.StandardError.ReadToEndAsync();

        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(Timeout);

        try
        {
            await process.WaitForExitAsync(timeout.Token);
        }
        catch (OperationCanceledException)
        {
            TryKill(process);
            await DrainAsync(standardOutput, standardError);

            if (cancellationToken.IsCancellationRequested)
                throw new OperationCanceledException(cancellationToken);

            return BuildProcessOutcome.FromTimeout(fileName);
        }

        string output = Merge(await standardOutput, await standardError);
        return new BuildProcessOutcome(fileName, process.ExitCode, output, TimedOut: false, NotFound: false);
    }

    /// <summary>Formats a finished outcome as a tool result: a one-line success, or a failure carrying the build's output.</summary>
    /// <param name="outcome">The finished process outcome.</param>
    /// <param name="errorLinesOnly">True to keep only lines that look like errors; falls back to the full output when none match.</param>
    public static ToolResult ToToolResult(BuildProcessOutcome outcome, bool errorLinesOnly)
    {
        if (outcome.NotFound)
            return ToolResult.Fail($"'{outcome.FileName}' was not found on this machine.");

        if (outcome.TimedOut)
            return ToolResult.Fail($"The build timed out after {Timeout.TotalMinutes} minutes and the process was killed.");

        if (outcome.ExitCode == 0)
            return ToolResult.Success("Success (exit code: 0)");

        string body = outcome.Output;
        if (errorLinesOnly)
        {
            List<string> errorLines = [.. outcome.Output
                .Split('\n', StringSplitOptions.RemoveEmptyEntries)
                .Where(line => ErrorLinePattern.IsMatch(line))
                .Select(line => line.TrimEnd('\r'))];

            if (errorLines.Count > 0)
                body = string.Join('\n', errorLines);
        }

        return ToolResult.Fail($"Failed (exit code: {outcome.ExitCode})\n{body}".TrimEnd());
    }

    /// <summary>The npm executable name for this platform.</summary>
    public static string NpmExecutable =>
        OperatingSystem.IsWindows() ? "npm.cmd" : "npm";

    private static string Merge(string standardOutput, string standardError) =>
        string.IsNullOrWhiteSpace(standardError)
            ? standardOutput
            : string.IsNullOrWhiteSpace(standardOutput)
                ? standardError
                : standardOutput.TrimEnd('\n') + '\n' + standardError;

    private static async Task DrainAsync(Task<string> standardOutput, Task<string> standardError)
    {
        try
        {
            await Task.WhenAny(Task.WhenAll(standardOutput, standardError), Task.Delay(KillDrainTimeout));
        }
        catch (IOException)
        {
            // Pipes are closing after the kill; output after a kill is irrelevant.
        }
        catch (ObjectDisposedException)
        {
            // Pipes are closing after the kill; output after a kill is irrelevant.
        }
    }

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
        catch (System.ComponentModel.Win32Exception)
        {
            // The platform refused the kill because the process is already gone.
        }
    }
}

/// <summary>The outcome of a build process run to completion, timeout, or a missing executable.</summary>
internal sealed record BuildProcessOutcome(string FileName, int? ExitCode, string Output, bool TimedOut, bool NotFound)
{
    public static BuildProcessOutcome FromTimeout(string fileName) => new(fileName, null, string.Empty, TimedOut: true, NotFound: false);

    public static BuildProcessOutcome ExecutableNotFound(string fileName) => new(fileName, null, string.Empty, TimedOut: false, NotFound: true);
}
