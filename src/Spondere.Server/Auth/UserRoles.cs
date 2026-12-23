namespace Spondere.Server.Auth;

/// <summary>The role values stored on user records.</summary>
internal static class UserRoles
{
    /// <summary>The administrative role. May manage users, sessions, and pairing tokens.</summary>
    public const string Admin = "admin";

    /// <summary>The standard role. No administrative surface.</summary>
    public const string User = "user";
}
