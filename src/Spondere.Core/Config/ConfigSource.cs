namespace Spondere.Core.Config;

/// <summary>The source a config value resolves through.</summary>
public enum ConfigSource
{
    /// <summary>The value is supplied directly in the profile.</summary>
    FreeForm,

    /// <summary>The value is a reference into a pool.</summary>
    Pool
}
