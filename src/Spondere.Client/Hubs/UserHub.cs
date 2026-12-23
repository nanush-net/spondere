using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Spondere.Client.Auth;
using Spondere.Client.Server;

namespace Spondere.Client.Hubs;

/// <summary>The hub the browser holds for self-service: profile and password.</summary>
/// <remarks>
/// Every operation acts on the calling user; there is no parameter that names another user. The password change
/// runs through <see cref="AuthService"/> because it needs the derived key material, not just HTTP access.
/// </remarks>
[Authorize]
public sealed class UserHub : Hub
{
    private readonly UserClient _user;
    private readonly AuthService _auth;

    /// <summary>Creates the hub over the self-service proxy and the auth service.</summary>
    /// <param name="user">The proxy to the server's self-service routes.</param>
    /// <param name="auth">The service holding the session's key material.</param>
    public UserHub(UserClient user, AuthService auth)
    {
        _user = user;
        _auth = auth;
    }

    /// <summary>Reads the caller's identity.</summary>
    /// <returns>The caller's id, name, email, and role. Never null.</returns>
    public Task<AuthMeDto> GetProfile()
        => _user.GetMeAsync(Context.ConnectionAborted);

    /// <summary>Replaces the caller's display name and email.</summary>
    /// <param name="username">The new display name.</param>
    /// <param name="email">The new login identifier.</param>
    /// <returns>The updated identity, or the server's refusal.</returns>
    public Task<HubResult<AuthMeDto>> UpdateProfile(string username, string email)
        => HubCalls.TryAsync(() => _user.UpdateProfileAsync(username, email, Context.ConnectionAborted));

    /// <summary>Changes the caller's password.</summary>
    /// <remarks>
    /// On success the server has revoked every existing session including this one and issued a fresh token,
    /// which this client swaps in. The browser session is unaffected.
    /// </remarks>
    /// <param name="currentPassword">The current password, checked locally first.</param>
    /// <param name="newPassword">The replacement. At least four characters.</param>
    /// <returns>True on success; otherwise the reason, phrased for the caller.</returns>
    public async Task<HubResult<bool>> ChangePassword(string currentPassword, string newPassword)
    {
        PasswordChangeOutcome outcome = await _auth.ChangePasswordAsync(
            currentPassword,
            newPassword,
            Context.ConnectionAborted);

        return outcome switch
        {
            PasswordChangeOutcome.Changed => HubResult<bool>.Success(true),
            PasswordChangeOutcome.CurrentPasswordIncorrect =>
                HubResult<bool>.Failure("The current password is incorrect."),
            PasswordChangeOutcome.NewPasswordTooShort =>
                HubResult<bool>.Failure("The new password must be at least 4 characters."),
            _ => HubResult<bool>.Failure("The password change could not be completed. Try again."),
        };
    }
}
