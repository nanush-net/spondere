using System.Text.Json;
using Spondere.Abstractions.Events;

namespace Spondere.Nodes.StreamOperations;

/// <summary>Reads usage figures off InferenceCompleted payloads.</summary>
/// <remarks>
/// InferenceCompleted payloads are written by the inference node with the provider's usage numbers; the field
/// names are the shared <see cref="EventDataFields"/> constants. A payload without the field, or with a value
/// that is not a number, yields null rather than a default — callers decide how to treat a missing figure.
/// </remarks>
internal static class InferenceUsage
{
    /// <summary>Reads the <c>input_tokens</c> field off an InferenceCompleted payload.</summary>
    /// <param name="envelope">The InferenceCompleted event.</param>
    /// <returns>The token count, or null when the field is absent or not a number.</returns>
    public static long? ReadInputTokens(EventEnvelope envelope)
    {
        if (envelope.Data is not JsonElement { ValueKind: JsonValueKind.Object } data)
            return null;
        if (!data.TryGetProperty(EventDataFields.InputTokens, out JsonElement tokens))
            return null;
        return tokens.ValueKind == JsonValueKind.Number && tokens.TryGetInt64(out long value) ? value : null;
    }
}
