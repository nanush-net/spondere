using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Spondere.Client.Services.Preferences;

namespace Spondere.Client.Hubs;

/// <summary>The hub the browser holds for this device's client preferences: read, write, and the theme catalog.</summary>
[Authorize]
public sealed class PreferencesHub : Hub
{
    private readonly ClientPreferencesService _preferences;

    public PreferencesHub(ClientPreferencesService preferences)
    {
        _preferences = preferences;
    }

    /// <summary>Gets this device's stored preferences.</summary>
    /// <returns>The stored theme, or null when none is stored or the stored theme is no longer available.</returns>
    public async Task<PreferencesDto> GetPreferences()
    {
        string? theme = await _preferences.GetThemeAsync(Context.ConnectionAborted);
        return new PreferencesDto(theme);
    }

    /// <summary>Lists every selectable theme.</summary>
    /// <returns>The two built-in themes, then one entry per user theme file found on this device, ordered by file name.</returns>
    public async Task<IReadOnlyList<ThemeDto>> ListThemes()
    {
        IReadOnlyList<ThemeInfo> themes = await _preferences.ListThemesAsync(Context.ConnectionAborted);
        return themes.Select(t => new ThemeDto(t.Id, t.DisplayName, t.BuiltIn)).ToList();
    }

    /// <summary>Stores the theme when it names a known theme.</summary>
    /// <param name="themeId">The theme to store, as returned by <see cref="ListThemes"/>.</param>
    /// <returns>Accepted when the theme was stored; otherwise the reason it was refused.</returns>
    public async Task<SetThemeResultDto> SetTheme(string themeId)
    {
        SetThemeResult result = await _preferences.SetThemeAsync(themeId, Context.ConnectionAborted);
        return new SetThemeResultDto(result.Accepted, result.Reason);
    }
}
