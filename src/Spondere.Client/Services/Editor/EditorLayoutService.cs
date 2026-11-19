using System.Text.Json;
using Spondere.Abstractions.Infrastructure;
using Spondere.Core.Persistence;

namespace Spondere.Client.Services.Editor;

/// <summary>Owns this device's editor layout file.</summary>
public sealed class EditorLayoutService
{
    private readonly string _path;
    private readonly ILogger<EditorLayoutService> _logger;

    internal EditorLayoutService(string path, ILogger<EditorLayoutService> logger)
    {
        _path = path;
        _logger = logger;
    }

    /// <summary>Loads the saved editor layout.</summary>
    /// <remarks>
    /// A missing file is an expected outcome: it means the editor has no saved layout yet. A file that does not
    /// parse is the same kind of outcome - the layout is a cache, so a corrupt one is a miss rather than a failure,
    /// and the editor opens on its factory layout instead of refusing to start. A file that cannot be read at all is
    /// not absorbed here: the disk failing is a fault the caller reports, not a layout the user has to rebuild.
    /// </remarks>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The saved layout, or null when there is none or it does not parse.</returns>
    /// <exception cref="IOException">The layout file could not be read.</exception>
    public async Task<EditorLayoutFile?> LoadAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(_path))
            return null;

        string json = await File.ReadAllTextAsync(_path, cancellationToken);

        try
        {
            return JsonSerializer.Deserialize<EditorLayoutFile>(json, SpondereJson.Options);
        }
        catch (JsonException ex)
        {
            _logger.LogWarning(
                ex,
                "Editor layout does not parse, starting from the factory layout: {Path}",
                _path);
            return null;
        }
    }

    /// <summary>Saves the editor layout, replacing any prior one.</summary>
    /// <param name="layout">The layout to save.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    public async Task SaveAsync(EditorLayoutFile layout, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);

        string json = JsonSerializer.Serialize(layout, SpondereJson.Options);
        await AtomicWrite.WriteAllTextAsync(_path, json, cancellationToken);
        _logger.LogDebug("Saved editor layout");
    }
}

/// <summary>The editor layout as it is stored.</summary>
/// <param name="OuterLayout">The outer FlexLayout model, serialized as a string.</param>
public sealed record EditorLayoutFile(string OuterLayout);
