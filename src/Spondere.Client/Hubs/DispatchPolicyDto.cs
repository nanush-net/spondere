namespace Spondere.Client.Hubs;

/// <summary>One dispatch grant as the browser renders it.</summary>
/// <remarks>
/// <see cref="Available"/> is false when no instance resolves for <see cref="InstanceId"/>: the target does not
/// exist, or it lives outside this client's readable stores. The grant itself is unchanged.
/// </remarks>
/// <param name="InstanceId">The instance id the grant names.</param>
/// <param name="Available">Whether an instance resolves for <paramref name="InstanceId"/> on this client.</param>
public sealed record DispatchPolicyDto(string InstanceId, bool Available);
