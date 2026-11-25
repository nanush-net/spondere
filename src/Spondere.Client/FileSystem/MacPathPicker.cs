namespace Spondere.Client.FileSystem;

/// <summary>Presents the macOS location dialog through the system's own scripting bridge.</summary>
/// <remarks>
/// <c>osascript</c> drives the same dialog Finder presents, so the result matches the platform. It is present on
/// every macOS install, and using it needs no package, no native interop, and nothing to sign.
/// <para>
/// AppleScript answers with an HFS path such as <c>Macintosh HD:Users:name</c>, so the script converts it with
/// <c>POSIX path of</c> rather than this process parsing it. That keeps the HFS format, which belongs to one
/// platform, out of this process entirely.
/// </para>
/// <para>
/// Dismissing the dialog makes AppleScript report error <c>-128</c>, which this type treats as a cancellation
/// rather than a failure.
/// </para>
/// </remarks>
public sealed class MacPathPicker : PathPickerBase
{
    /// <summary>The exit code AppleScript uses for a dialog the user dismissed.</summary>
    private const string CancelledMarker = "-128";

    /// <summary>Presents the macOS location dialog.</summary>
    /// <param name="request">What to select and how to present the dialog.</param>
    /// <param name="cancellationToken">Cancels the wait for the user's answer.</param>
    /// <returns>The outcome. Never null.</returns>
    protected override async Task<PathPickResult> PresentAsync(
        PathPickRequest request,
        CancellationToken cancellationToken)
    {
        ChildProcessResult result = await ChildProcess.RunAsync(
            "osascript", ["-e", BuildScript(request)], cancellationToken);

        if (result.Missing)
        {
            return PathPickResult.Unavailable(
                "This machine has no macOS scripting bridge, so the system location dialog cannot open.");
        }

        string output = result.StandardOutput.Trim();

        if (result.ExitCode == 0 && output.Length > 0)
            return CanonicalPick(output);

        // AppleScript reports a dismissed dialog on standard error, not on the exit code alone.
        string diagnostic = result.StandardError.Trim();

        if (diagnostic.Contains(CancelledMarker, StringComparison.Ordinal))
            return PathPickResult.Cancelled();

        return PathPickResult.Failed(
            diagnostic.Length > 0
                ? $"The system location dialog could not open: {diagnostic}"
                : "The system location dialog returned nothing. Try again, or type the path by hand.");
    }

    /// <summary>Builds the AppleScript that presents the dialog and prints a POSIX path.</summary>
    /// <remarks>
    /// The prompt becomes part of a script literal, so its quote characters are escaped for AppleScript's string
    /// syntax rather than for a shell. The script reaches <c>osascript</c> as one argument and no shell parses it.
    /// <para>
    /// <c>default location</c> takes an alias rather than a POSIX file, so the script coerces the starting folder
    /// into one.
    /// </para>
    /// </remarks>
    /// <param name="request">What to select and how to present the dialog.</param>
    /// <returns>The script, as one <c>-e</c> argument. Never null.</returns>
    private static string BuildScript(PathPickRequest request)
    {
        string prompt = Escape(request.Title);
        string verb = request.Mode == PickMode.File ? "choose file" : "choose folder";

        if (string.IsNullOrWhiteSpace(request.StartPath))
            return $"POSIX path of ({verb} with prompt \"{prompt}\")";

        string start = Escape(request.StartPath);

        return $"POSIX path of ({verb} with prompt \"{prompt}\" default location (POSIX file \"{start}\" as alias))";
    }

    /// <summary>Escapes a path for use inside an AppleScript string literal.</summary>
    /// <param name="value">The value to escape.</param>
    /// <returns>The escaped value. Never null.</returns>
    private static string Escape(string value)
        => value.Replace("\\", "\\\\").Replace("\"", "\\\"");
}
