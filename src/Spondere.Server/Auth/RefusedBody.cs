namespace Spondere.Server.Auth;

/// <summary>Response body reporting why a request was refused.</summary>
/// <param name="Error">What was wrong and what to do about it.</param>
internal sealed record RefusedBody(string Error);
