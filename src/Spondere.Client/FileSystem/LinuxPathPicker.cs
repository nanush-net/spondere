namespace Spondere.Client.FileSystem;

/// <summary>Presents the desktop environment's own location dialog on Linux.</summary>
/// <remarks>
/// Linux has no single dialog API, so this looks for the tools a desktop actually ships, in order: Zenity, which
/// GNOME and most GTK desktops provide, and then KDialog, which KDE provides. The first one found is the one that
/// runs, because guessing a single tool would be wrong on most desktops.
/// <para>
/// The XDG desktop portal is deliberately left out of that chain. Its file chooser is asynchronous: it returns a
/// handle and answers later on a D-Bus signal, so a single call cannot drive it. A desktop with neither tool reports
/// <see cref="PathPickStatus.Unavailable"/>, and the caller falls back to the in-browser picker.
/// </para>
/// <para>
/// A machine with no desktop session at all reports <see cref="PathPickStatus.Unavailable"/> as well, because a
/// missing desktop is not a failure.
/// </para>
/// </remarks>
public sealed class LinuxPathPicker : PathPickerBase
{
    /// <summary>Presents the desktop's location dialog.</summary>
    /// <param name="request">What to select and how to present the dialog.</param>
    /// <param name="cancellationToken">Cancels the wait for the user's answer.</param>
    /// <returns>The outcome. Never null.</returns>
    protected override async Task<PathPickResult> PresentAsync(
        PathPickRequest request,
        CancellationToken cancellationToken)
    {
        // A session with no display server has no dialog to draw, whatever tools are installed.
        if (!HasDisplayServer())
        {
            return PathPickResult.Unavailable(
                "This machine has no desktop session, so the system location dialog cannot open.");
        }

        foreach (PathDialog dialog in Dialogs)
        {
            if (!await dialog.IsAvailableAsync(cancellationToken))
                continue;

            return await dialog.RunAsync(request, cancellationToken);
        }

        return PathPickResult.Unavailable(
            "This machine has no location dialog available (neither zenity nor kdialog is installed).");
    }

    /// <summary>Reports whether a display server is present.</summary>
    /// <remarks>
    /// A Wayland session may set only <c>WAYLAND_DISPLAY</c> and an X session may set only <c>DISPLAY</c>, so either
    /// one counts. A session that sets neither has no window to attach a dialog to.
    /// </remarks>
    /// <returns>True when a display server is present.</returns>
    private static bool HasDisplayServer()
        => !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("DISPLAY"))
            || !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("WAYLAND_DISPLAY"));

    /// <summary>The location dialogs to try, in order of preference.</summary>
    /// <remarks>
    /// A multi-file zenity pick takes <c>--multiple --separator</c> with a line feed, so the output splits one
    /// path per line. A multi-file kdialog pick takes <c>--multiple --separate-output</c>, which prints one
    /// path per line. Folder picks stay single either way.
    /// </remarks>
    private static readonly PathDialog[] Dialogs =
    [
        new(
            executable: "zenity",
            arguments: request => request.Mode == PickMode.File
                ? FileDialogArguments(
                    request,
                    single: ["--file-selection", "--title", request.Title, .. StartArgument(request)],
                    multiple: ["--file-selection", "--multiple", "--separator=\n", "--title", request.Title, .. StartArgument(request)])
                : ["--file-selection", "--directory", "--title", request.Title, .. StartArgument(request)]),

        new(
            executable: "kdialog",
            arguments: request => request.Mode == PickMode.File
                ? FileDialogArguments(
                    request,
                    single: ["--getopenfilename", request.StartPath ?? ".", "--title", request.Title],
                    multiple: ["--getopenfilename", request.StartPath ?? ".", "--multiple", "--separate-output", "--title", request.Title])
                : ["--getexistingdirectory", request.StartPath ?? ".", "--title", request.Title])
    ];

    /// <summary>Picks the single- or multi-file argument list for one request.</summary>
    /// <param name="request">The pick request.</param>
    /// <param name="single">The arguments for a single-file dialog.</param>
    /// <param name="multiple">The arguments for a multi-file dialog.</param>
    /// <returns>The dialog's arguments.</returns>
    private static string[] FileDialogArguments(PathPickRequest request, string[] single, string[] multiple)
        => request.AllowMultiple ? multiple : single;

    /// <summary>The start-directory argument, when the caller named one.</summary>
    /// <param name="request">The pick request.</param>
    /// <returns>The argument list fragment, or an empty list when there is no start path.</returns>
    private static string[] StartArgument(PathPickRequest request)
        => string.IsNullOrWhiteSpace(request.StartPath) ? [] : ["--filename", request.StartPath];

    /// <summary>One tool that can present a location dialog.</summary>
    private sealed class PathDialog
    {
        private readonly string _executable;
        private readonly Func<PathPickRequest, string[]> _arguments;

        /// <summary>Describes a dialog tool.</summary>
        /// <param name="executable">The tool's executable name.</param>
        /// <param name="arguments">Builds the tool's arguments for one request.</param>
        public PathDialog(string executable, Func<PathPickRequest, string[]> arguments)
        {
            _executable = executable;
            _arguments = arguments;
        }

        /// <summary>Reports whether this tool exists on this machine.</summary>
        /// <param name="cancellationToken">Cancels the probe.</param>
        /// <returns>True when the tool can be run.</returns>
        public async Task<bool> IsAvailableAsync(CancellationToken cancellationToken)
        {
            // `which` behaves the same on every Linux: it prints the resolved path and exits 0,
            // or prints nothing and exits non-zero.
            ChildProcessResult probe = await ChildProcess.RunAsync("which", [_executable], cancellationToken);
            return !probe.Missing && probe.ExitCode == 0;
        }

        /// <summary>Runs this tool and reports what the user chose.</summary>
        /// <param name="request">What to select and how to present the dialog.</param>
        /// <param name="cancellationToken">Cancels the wait for the user's answer.</param>
        /// <returns>The outcome. Never null.</returns>
        public async Task<PathPickResult> RunAsync(
            PathPickRequest request,
            CancellationToken cancellationToken)
        {
            ChildProcessResult result = await ChildProcess.RunAsync(
                _executable, _arguments(request), cancellationToken);

            if (result.Missing)
            {
                return PathPickResult.Unavailable(
                    $"The system location dialog could not be found ('{_executable}' is not installed).");
            }

            string output = result.StandardOutput.Trim();

            // A tool that printed a path succeeded, whatever it exited with: some desktops report
            // their own bookkeeping on the exit code and still answer.
            if (output.Length > 0)
                return CanonicalPickMany(SplitLines(output));

            // Nothing printed, and a diagnostic on standard error: the dialog failed to open
            // rather than being dismissed.
            if (result.ExitCode != 0 && result.StandardError.Trim().Length > 0)
            {
                return PathPickResult.Failed(
                    $"The system location dialog could not open: {result.StandardError.Trim()}");
            }

            return PathPickResult.Cancelled();
        }
    }
}
