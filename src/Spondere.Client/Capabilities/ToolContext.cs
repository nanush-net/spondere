using Spondere.Abstractions.Tools;

namespace Spondere.Client.Capabilities;

/// <inheritdoc/>
internal sealed class ToolContext : IToolContext
{
    private readonly IReadOnlyDictionary<Type, object> _capabilities;

    /// <inheritdoc/>
    public IReadOnlyDictionary<string, object> ParameterValues { get; }

    /// <inheritdoc/>
    public string StreamId { get; }

    /// <summary>Creates a tool context.</summary>
    /// <param name="parameterValues">Validated argument values keyed by parameter name.</param>
    /// <param name="capabilities">Granted capabilities, keyed by interface.</param>
    /// <param name="streamId">Id of the stream the tool runs on.</param>
    public ToolContext(
        IReadOnlyDictionary<string, object> parameterValues,
        IReadOnlyDictionary<Type, object> capabilities,
        string streamId)
    {
        ParameterValues = parameterValues;
        _capabilities = capabilities;
        StreamId = streamId;
    }

    /// <inheritdoc/>
    public T? GetCapability<T>() where T : class =>
        _capabilities.TryGetValue(typeof(T), out object? capability) ? (T)capability : null;

    /// <inheritdoc/>
    public bool TryGetCapability<T>(out T? capability) where T : class
    {
        if (_capabilities.TryGetValue(typeof(T), out object? raw))
        {
            capability = (T)raw;
            return true;
        }

        capability = null;
        return false;
    }
}
