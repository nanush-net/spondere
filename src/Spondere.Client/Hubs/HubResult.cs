using Spondere.Client.Server;

namespace Spondere.Client.Hubs;

/// <summary>The outcome of a hub operation whose failure the browser needs to act on.</summary>
/// <typeparam name="T">The payload on success.</typeparam>
/// <param name="Ok">True when the operation completed.</param>
/// <param name="Error">The server's refusal message when <paramref name="Ok"/> is false; otherwise null.</param>
/// <param name="Value">The payload on success; otherwise the default for <typeparamref name="T"/>.</param>
public sealed record HubResult<T>(bool Ok, string? Error, T? Value)
{
    /// <summary>Creates a success outcome.</summary>
    /// <param name="value">The payload to carry.</param>
    /// <returns>An outcome with Ok set. Never null.</returns>
    internal static HubResult<T> Success(T value) => new(true, null, value);

    /// <summary>Creates a refusal outcome carrying the server's own reason.</summary>
    /// <param name="error">The reason, phrased for the person who acted. Never null or empty.</param>
    /// <returns>An outcome with Ok unset. Never null.</returns>
    internal static HubResult<T> Failure(string error) => new(false, error, default);
}

/// <summary>Runs hub work that may be refused by the server and turns the refusal into a <see cref="HubResult{T}"/>.</summary>
internal static class HubCalls
{
    /// <summary>Calls the operation and wraps the outcome.</summary>
    /// <remarks>
    /// Only a server refusal becomes a failed <see cref="HubResult{T}"/>. A transport failure or a defect throws,
    /// so it surfaces as a generic error rather than as something the browser renders as a server message.
    /// </remarks>
    /// <typeparam name="T">The payload type on success.</typeparam>
    /// <param name="call">The operation to run.</param>
    /// <returns>The success outcome, or the refusal. Never null.</returns>
    internal static async Task<HubResult<T>> TryAsync<T>(Func<Task<T>> call)
    {
        try
        {
            return HubResult<T>.Success(await call());
        }
        catch (ServerRefusedException refusal)
        {
            return HubResult<T>.Failure(refusal.Message);
        }
    }
}
