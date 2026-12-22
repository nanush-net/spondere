using Spondere.Client.Auth;
using Spondere.Client.Services.Entities;
using Spondere.Client.Services.Pools;

namespace Spondere.Client.Services.Bootstrap;

/// <summary>Creates what a new user starts with on their first sign-in.</summary>
/// <remarks>
/// Signing in is the trigger. No part of the sign-in waits on this service.
/// The project and the templates are per user. The pools are server-wide.
/// Runs on every sign-in. Each step is content-idempotent, so a failed step runs again on the next sign-in.
/// </remarks>
internal sealed class TemplateBootstrapper : BackgroundService
{
    private readonly AuthService _auth;
    private readonly EntityService _entities;
    private readonly PoolService _pools;
    private readonly IHostEnvironment _environment;
    private readonly ILogger<TemplateBootstrapper> _logger;

    private readonly SemaphoreSlim _signIn = new(0);

    public TemplateBootstrapper(
        AuthService auth,
        EntityService entities,
        PoolService pools,
        IHostEnvironment environment,
        ILogger<TemplateBootstrapper> logger)
    {
        _auth = auth;
        _entities = entities;
        _pools = pools;
        _environment = environment;
        _logger = logger;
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

        try
        {
            await TemplateBootLoader.EnsureTemplatesAsync(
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
    }

    private void OnSignedIn() => _signIn.Release();
}
