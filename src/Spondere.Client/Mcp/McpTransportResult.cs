namespace Spondere.Client.Mcp;

/// <summary>The outcome of an MCP transport operation.</summary>
/// <remarks>
/// Expected failures (server unreachable, malformed responses, bad startup config) are reported
/// as a failed result with user-facing text, not as exceptions. Exceptions are reserved for
/// programming errors.
/// </remarks>
public record McpTransportResult
{
    /// <summary>Whether the operation succeeded.</summary>
    public bool Success { get; }

    /// <summary>A user-facing one-line summary. Populated on failure; may also be set on success.</summary>
    public string? Summary { get; }

    /// <summary>What happened: what was expected and what was found.</summary>
    public string? Detail { get; }

    /// <summary>What the user can do next to fix the problem.</summary>
    public string? ResolutionTip { get; }

    private protected McpTransportResult(bool success, string? summary, string? detail, string? resolutionTip)
    {
        Success = success;
        Summary = summary;
        Detail = detail;
        ResolutionTip = resolutionTip;
    }

    /// <summary>Creates a successful result.</summary>
    /// <param name="summary">An optional user-facing one-line summary.</param>
    /// <returns>A successful result.</returns>
    public static McpTransportResult Ok(string? summary = null) => new(true, summary, null, null);

    /// <summary>Creates a failed result.</summary>
    /// <param name="summary">A user-facing one-line summary of what failed.</param>
    /// <param name="detail">What happened: what was expected and what was found.</param>
    /// <param name="resolutionTip">What the user can do next to fix the problem.</param>
    /// <returns>A failed result.</returns>
    public static McpTransportResult Failed(string summary, string detail, string resolutionTip) => new(false, summary, detail, resolutionTip);
}

/// <summary>The outcome of an MCP transport operation that produces a value.</summary>
/// <typeparam name="T">The type of value produced on success.</typeparam>
public sealed record McpTransportResult<T> : McpTransportResult
{
    /// <summary>The value produced on success. Default when the operation failed.</summary>
    public T? Value { get; }

    private McpTransportResult(bool success, T? value, string? summary, string? detail, string? resolutionTip)
        : base(success, summary, detail, resolutionTip)
    {
        Value = value;
    }

    /// <summary>Creates a successful result carrying a value.</summary>
    /// <param name="value">The value produced by the operation.</param>
    /// <param name="summary">An optional user-facing one-line summary.</param>
    /// <returns>A successful result carrying the value.</returns>
    public static McpTransportResult<T> Ok(T value, string? summary = null) => new(true, value, summary, null, null);

    /// <summary>Creates a failed result.</summary>
    /// <param name="summary">A user-facing one-line summary of what failed.</param>
    /// <param name="detail">What happened: what was expected and what was found.</param>
    /// <param name="resolutionTip">What the user can do next to fix the problem.</param>
    /// <returns>A failed result with no value.</returns>
    public new static McpTransportResult<T> Failed(string summary, string detail, string resolutionTip) => new(false, default, summary, detail, resolutionTip);
}
