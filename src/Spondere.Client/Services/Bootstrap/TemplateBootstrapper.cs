using Spondere.Client.Auth;
using Spondere.Client.Hubs;
using Spondere.Client.Server;
using Spondere.Client.Services.Entities;
using Spondere.Client.Services.Pools;

namespace Spondere.Client.Services.Bootstrap;

/// <summary>Creates what a new user starts with on their first sign-in.</summary>
/// <remarks>
/// Signing in is the trigger. No part of the sign-in waits on this service.
/// The project is per user. The pools are server-wide. The templates are created once, by the first admin to
/// sign in, and published as shared so every user sees them; non-admins never seed them. A failed share rolls
/// the bundle back on the server and is reported to the admin's browsers.
/// Runs on every sign-in. Each step is content-idempotent, so a failed step runs again on the next sign-in.
/// </remarks>
internal sealed class TemplateBootstrapper : BackgroundService
{
    private readonly AuthService _auth;
    private readonly EntityService _entities;
    private readonly PoolService _pools;
    private readonly IHostEnvironment _environment;
    private readonly ILogger<TemplateBootstrapper> _logger;
    private readonly EntityNotifier _notifier;
    private readonly TemplateShareReport _report;

    private readonly SemaphoreSlim _signIn = new(0);

    public TemplateBootstrapper(
        AuthService auth,
        EntityService entities,
        PoolService pools,
        IHostEnvironment environment,
        ILogger<TemplateBootstrapper> logger,
        EntityNotifier notifier,
        TemplateShareReport report)
    {
        _auth = auth;
        _entities = entities;
        _pools = pools;
        _environment = environment;
        _logger = logger;
        _notifier = notifier;
        _report = report;
    }

    /// <summary>Waits for each sign-in and runs the bootstrap for it.</summary>
    /// <param name="stoppingToken">Signalled when the host stops.</param>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _auth.SignedIn += OnSignedIn;

        try
        {
            while (true)
            {
                await _signIn.WaitAsync(stoppingToken);
                await LoadAsync(stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // The host is stopping. A half-loaded template set is finished by the next run, which starts by
            // asking whether any archetype exists.
        }
        finally
        {
            _auth.SignedIn -= OnSignedIn;
        }
    }

    private async Task LoadAsync(CancellationToken cancellationToken)
    {
        // In dev, templates live at the repo root: ../../templates from the project
        // folder, which is the working directory when running via dotnet run. In a
        // published binary, templates are copied next to the executable, so the
        // content root (the executable's directory) is the right base.
        bool isDev = File.Exists(Path.Combine(Directory.GetCurrentDirectory(), "appsettings.json"));
        string templatesRoot = isDev
            ? Path.GetFullPath("../../templates", Directory.GetCurrentDirectory())
            : Path.Combine(_environment.ContentRootPath, "templates");

        try
        {
            await TemplateBootLoader.EnsureDefaultProjectAsync(_entities, _logger, cancellationToken);
        }
        catch (HttpRequestException ex)
        {
            _logger.LogError(ex, "Default project bootstrap failed; the next sign-in retries");
        }

        try
        {
            await TemplateBootLoader.EnsurePoolsAsync(_pools, templatesRoot, _logger, cancellationToken);
        }
        catch (HttpRequestException ex)
        {
            _logger.LogError(ex, "Pool bootstrap failed; the next sign-in retries");
        }

        bool isAdmin = string.Equals(_auth.GetRole(), "admin", StringComparison.Ordinal);
        if (!isAdmin)
        {
            // The shared templates are the admin's to seed and publish; a non-admin sees them once the admin has signed in.
            _logger.LogDebug("Not the admin; skipping the template bootstrap");
            return;
        }

        TemplateBootLoader.TemplateSeedResult seed = new([], []);
        try
        {
            seed = await TemplateBootLoader.EnsureTemplatesAsync(
                _entities,
                templatesRoot,
                _logger,
                cancellationToken);
        }
        catch (HttpRequestException ex)
        {
            // The templates load on the next sign-in. A sign-in that already succeeded must not be undone by this,
            // and the client runs without them.
            _logger.LogError(ex, "Template bootstrap failed; the next sign-in retries");
        }

        await PublishBundlesAsync(seed, cancellationToken);
    }

    /// <summary>Shares the freshly seeded bundles and records any failures for the admin.</summary>
    private async Task PublishBundlesAsync(TemplateBootLoader.TemplateSeedResult seed, CancellationToken cancellationToken)
    {
        List<TemplateShareFailure> failures = [.. seed.Failures];

        foreach (TemplateBootLoader.TemplateBundle bundle in seed.Bundles)
        {
            try
            {
                await _entities.PublishBundleAsync(bundle.ArchetypeId, bundle.InstanceIds, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                // One bad bundle must not take down the rest or the sign-in that follows.
                string reason = ex switch
                {
                    ServerRefusedException refused => refused.Message,
                    HttpRequestException => "The server could not be reached. Share the template from the catalog once it is reachable.",
                    _ => "The share failed unexpectedly. Share the template from the catalog.",
                };
                _logger.LogError(ex, "Sharing template {Template} failed", bundle.Name);
                failures.Add(new TemplateShareFailure(bundle.Name, reason));
            }
        }

        // Nothing seeded and nothing failed: an ordinary sign-in on an already-seeded install.
        // Leaving any pending report untouched keeps it visible until the admin dismisses it.
        if (seed.Bundles.Count == 0 && failures.Count == 0)
            return;

        _report.Set(failures);

        if (failures.Count == 0)
        {
            _logger.LogInformation("Shared {Count} template bundle(s)", seed.Bundles.Count);
            return;
        }

        _logger.LogWarning("{Count} template bundle(s) could not be shared; the admin was notified", failures.Count);
        _notifier.PushTemplateShareFailures(failures);
    }

    private void OnSignedIn() => _signIn.Release();
}
