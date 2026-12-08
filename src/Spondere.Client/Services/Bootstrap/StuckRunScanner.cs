using Spondere.Client.Auth;
using Spondere.Client.Services.Runs;

namespace Spondere.Client.Services.Bootstrap;

/// <summary>Scans the user's streams for stuck runs once per sign-in.</summary>
/// <remarks>
/// A run whose process died before the run reached a terminal event leaves a dangling <c>RunStarted</c> on the
/// tape. The scan aborts each such run and fires the pre-abort cleanup, so the stream is usable again without
/// manual intervention. It runs once per sign-in, on its own task, so nothing about sign-in waits for it.
/// </remarks>
internal sealed class StuckRunScanner : BackgroundService
{
    private readonly AuthService _auth;
    private readonly RunService _runService;
    private readonly ILogger<StuckRunScanner> _logger;

    private readonly SemaphoreSlim _signIn = new(0);

    public StuckRunScanner(AuthService auth, RunService runService, ILogger<StuckRunScanner> logger)
    {
        _auth = auth;
        _runService = runService;
        _logger = logger;
    }

    /// <summary>Waits for sign-ins and scans for stuck runs after each one.</summary>
    /// <param name="stoppingToken">Signalled when the host stops.</param>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _auth.SignedIn += OnSignedIn;

        try
        {
            while (true)
            {
                await _signIn.WaitAsync(stoppingToken);

                try
                {
                    await _runService.ScanForStuckRunsAsync(stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    // The scan is fault-isolated per stream; reaching here means the scan itself failed.
                    _logger.LogError(ex, "Stuck-run scan failed; the next sign-in scans again");
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // The host is stopping.
        }
        finally
        {
            _auth.SignedIn -= OnSignedIn;
        }
    }

    private void OnSignedIn() => _signIn.Release();
}
