using Spondere.Client.Auth;
using Spondere.Client.Services.Entities;

namespace Spondere.Client.Services.Bootstrap;

/// <summary>Creates what a new user starts with on their first sign-in.</summary>
/// <remarks>
/// The default project and the shipped templates are the user's own data and the server partitions data by
/// user, so they cannot exist before somebody is signed in. Signing in is therefore the trigger, and this waits
/// for it rather than any part of the sign-in waiting for this: a bootstrap that failed would otherwise be able
/// to fail a login the server had already accepted.
/// <para>
/// It runs again on each sign-in, because the loader is idempotent on content: after the first run the check is one
/// list call, and a run that failed retries on the next sign-in instead of waiting for a restart.
/// </para>
/// </remarks>
internal sealed class TemplateBootstrapper : BackgroundService
{
    private readonly AuthService _auth;
    private readonly EntityService _entities;
    private readonly IHostEnvironment _environment;
    private readonly ILogger<TemplateBootstrapper> _logger;

    private readonly SemaphoreSlim _signIn = new(0);

    public TemplateBootstrapper(
        AuthService auth,
        EntityService entities,
        IHostEnvironment environment,
        ILogger<TemplateBootstrapper> logger)
    {
        _auth = auth;
        _entities = entities;
        _environment = environment;
        _logger = logger;
    }

    /// <summary>Waits for a sign-in and loads the templates, once per sign-in.</summary>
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
