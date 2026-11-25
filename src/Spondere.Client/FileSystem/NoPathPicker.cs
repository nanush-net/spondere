namespace Spondere.Client.FileSystem;

/// <summary>A picker for a machine that has no system dialog.</summary>
/// <remarks>
/// This is registered when the platform is not one this client has a picker for. It reports
/// <see cref="PathPickStatus.Unavailable"/>, which is what makes the caller fall back to the in-browser picker
/// instead of failing.
/// </remarks>
public sealed class NoPathPicker : IPathPicker
{
    /// <summary>Reports that this machine has no system dialog.</summary>
    /// <param name="request">What would have been selected. Unused.</param>
    /// <param name="cancellationToken">Cancels the request. Unused, because there is nothing to wait for.</param>
    /// <returns>Always <see cref="PathPickStatus.Unavailable"/>. Never null.</returns>
    public Task<PathPickResult> PickAsync(PathPickRequest request, CancellationToken cancellationToken)
        => Task.FromResult(PathPickResult.Unavailable(
            "This platform has no system location dialog wired up, so the in-browser picker is used instead."));
}
