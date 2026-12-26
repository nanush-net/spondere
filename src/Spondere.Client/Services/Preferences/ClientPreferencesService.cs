using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Spondere.Abstractions.Infrastructure;
using Spondere.Core.Persistence;

namespace Spondere.Client.Services.Preferences;

/// <summary>The client preferences as stored on this device.</summary>
/// <remarks>A null <see cref="Theme"/> means no preference was stored; the caller treats it as the built-in default.</remarks>
public sealed record PreferencesFile(string? Theme);

/// <summary>One selectable theme.</summary>
/// <param name="Id">Stable identifier. Built-ins are <c>dark</c>, <c>light</c> and <c>dark-gray</c>; a user theme is <c>user:</c> followed by its file name.</param>
/// <param name="DisplayName">Name shown in the picker.</param>
/// <param name="BuiltIn">True for the themes that ship with the client.</param>
public sealed record ThemeInfo(string Id, string DisplayName, bool BuiltIn);

/// <summary>The outcome of a theme change request.</summary>
/// <param name="Accepted">True when the theme was stored.</param>
/// <param name="Reason">Why the request was refused. Null when <paramref name="Accepted"/> is true.</param>
public sealed record SetThemeResult(bool Accepted, string? Reason);

/// <summary>Owns this device's client preferences file and the theme catalog.</summary>
/// <remarks>
/// The preferences file is a single JSON object in the device root. A missing or unreadable file
/// yields the defaults rather than an error: the preferences are conveniences, and a corrupt file
/// must not block the client from starting. The theme catalog is the built-in themes plus one
/// entry per <c>.css</c> file in the themes directory. A user theme file declares its display name
/// with a <c>/* @name: ... */</c> comment near the top; the file name without extension is the fallback.
/// </remarks>
public sealed partial class ClientPreferencesService
{
    private const string DarkThemeId = "dark";
    private const string LightThemeId = "light";
    private const string DarkGrayThemeId = "dark-gray";
    private const string UserThemePrefix = "user:";
    private const int HeaderScanBytes = 2048;

    private readonly string _preferencesPath;
    private readonly string _themesRoot;
    private readonly ILogger<ClientPreferencesService> _logger;

    internal ClientPreferencesService(string preferencesPath, string themesRoot, ILogger<ClientPreferencesService> logger)
    {
        _preferencesPath = preferencesPath;
        _themesRoot = themesRoot;
        _logger = logger;
    }

    /// <summary>Gets the stored theme, or null when none is stored or the stored theme is no longer available.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The theme id, or null for the default.</returns>
    public async Task<string?> GetThemeAsync(CancellationToken cancellationToken)
    {
        PreferencesFile? file = await LoadAsync(cancellationToken);
        if (file?.Theme is not { } theme)
            return null;

        if (IsKnownTheme(theme))
            return theme;

        _logger.LogWarning("Stored theme {Theme} is not available; falling back to the default", theme);
        return null;
    }

    /// <summary>Lists every selectable theme: the built-ins, then one entry per theme file found in the themes directory.</summary>
    /// <param name="cancellationToken">Cancels the scan.</param>
    /// <returns>The built-in themes first, then the user themes ordered by file name.</returns>
    public Task<IReadOnlyList<ThemeInfo>> ListThemesAsync(CancellationToken cancellationToken)
    {
        List<ThemeInfo> themes =
        [
            new ThemeInfo(DarkThemeId, "Dark", BuiltIn: true),
            new ThemeInfo(LightThemeId, "Light", BuiltIn: true),
            new ThemeInfo(DarkGrayThemeId, "Dark Gray", BuiltIn: true),
        ];

        cancellationToken.ThrowIfCancellationRequested();
        if (Directory.Exists(_themesRoot))
        {
            try
            {
                foreach (string file in Directory.EnumerateFiles(_themesRoot, "*.css").OrderBy(Path.GetFileName, StringComparer.OrdinalIgnoreCase))
                {
                    string fileName = Path.GetFileName(file);
                    themes.Add(new ThemeInfo(UserThemePrefix + fileName, ReadDisplayName(file, fileName), BuiltIn: false));
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // A unreadable themes folder must not hide the built-in themes from the menu.
                _logger.LogWarning(ex, "Themes directory could not be enumerated, listing built-ins only: {Path}", _themesRoot);
            }
        }

        return Task.FromResult<IReadOnlyList<ThemeInfo>>(themes);
    }

    /// <summary>Stores the theme when it names a known theme.</summary>
    /// <param name="themeId">The theme to store. Built-ins are <c>dark</c> and <c>light</c>; a user theme is <c>user:</c> followed by its file name.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <returns>Accepted when the theme was stored; otherwise the reason it was refused.</returns>
    public async Task<SetThemeResult> SetThemeAsync(string themeId, CancellationToken cancellationToken)
    {
        if (!IsKnownTheme(themeId))
            return new SetThemeResult(false, $"Unknown theme '{themeId}'.");

        PreferencesFile current = await LoadAsync(cancellationToken) ?? new PreferencesFile(null);
        string json = JsonSerializer.Serialize(current with { Theme = themeId }, SpondereJson.Options);

        Directory.CreateDirectory(Path.GetDirectoryName(_preferencesPath)!);
        await AtomicWrite.WriteAllTextAsync(_preferencesPath, json, cancellationToken);
        _logger.LogDebug("Stored theme {Theme}", themeId);
        return new SetThemeResult(true, null);
    }

    private async Task<PreferencesFile?> LoadAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(_preferencesPath))
            return null;

        string json;
        try
        {
            json = await File.ReadAllTextAsync(_preferencesPath, cancellationToken);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(ex, "Preferences file could not be read, using defaults: {Path}", _preferencesPath);
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<PreferencesFile>(json, SpondereJson.Options);
        }
        catch (JsonException ex)
        {
            _logger.LogWarning(ex, "Preferences file does not parse, using defaults: {Path}", _preferencesPath);
            return null;
        }
    }

    private bool IsKnownTheme(string themeId)
    {
        if (themeId is DarkThemeId or LightThemeId or DarkGrayThemeId)
            return true;

        if (!themeId.StartsWith(UserThemePrefix, StringComparison.Ordinal))
            return false;

        string fileName = themeId[UserThemePrefix.Length..];
        return fileName.Length > 0
            && fileName.IndexOfAny(Path.GetInvalidFileNameChars()) < 0
            && fileName.EndsWith(".css", StringComparison.OrdinalIgnoreCase)
            && File.Exists(Path.Combine(_themesRoot, fileName));
    }

    private string ReadDisplayName(string path, string fileName)
    {
        try
        {
            using FileStream stream = File.OpenRead(path);
            byte[] buffer = new byte[HeaderScanBytes];
            int read = stream.Read(buffer, 0, buffer.Length);
            string header = Encoding.UTF8.GetString(buffer, 0, read);
            Match match = NamePattern().Match(header);
            if (match.Success)
            {
                string name = match.Groups[1].Value.Trim();
                if (name.Length > 0)
                    return name;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(ex, "Theme file {Path} could not be read for its display name", path);
        }

        return Path.GetFileNameWithoutExtension(fileName);
    }

    [GeneratedRegex(@"@name:\s*([^*\r\n]+)", RegexOptions.None, 1000)]
    private static partial Regex NamePattern();
}
