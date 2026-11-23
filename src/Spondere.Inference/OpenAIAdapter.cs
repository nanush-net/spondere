using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Spondere.Abstractions.Capabilities.Interfaces;
using Spondere.Abstractions.Inference;
using Microsoft.Extensions.Logging;
using Spondere.Abstractions.Tools;
using Spondere.Abstractions.Types.Resources;

namespace Spondere.Inference;

/// <summary>Translates between Spondere's canonical request and result shapes to an OpenAI-compatible provider's wire format.</summary>
/// <remarks>
/// Translates a fully resolved <see cref="LlmInferenceRequest"/> to chat-completions JSON and parses the
/// server-sent event stream back to a canonical <see cref="InferenceResult"/>. One adapter serves both pools:
/// a local pool calls the provider directly, and a server pool dispatches through the server.
/// The adapter is pure serialization. The extractor resolved the content, so the adapter fetches nothing and
/// holds no content store.
/// </remarks>
public sealed class OpenAIAdapter : IInferenceAdapter
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private readonly ILogger<OpenAIAdapter> _logger;

    public OpenAIAdapter(ILogger<OpenAIAdapter> logger)
    {
        _logger = logger;
    }

    /// <summary>The provider's API path, appended to the endpoint URL.</summary>
    /// <value>Always "/v1/chat/completions".</value>
    public string RequestPath => "/v1/chat/completions";

    /// <summary>Builds the provider's authentication headers.</summary>
    /// <remarks>
    /// An OpenAI-compatible endpoint takes a bearer token. No credential means no header, which is the normal
    /// case for a local inference server.
    /// </remarks>
    /// <param name="apiKey">The endpoint's credential, or null when the endpoint has none.</param>
    /// <returns>One authorization header, or an empty list when no credential was supplied. Never null.</returns>
    public IReadOnlyList<KeyValuePair<string, string>> RequestHeaders(string? apiKey)
        => string.IsNullOrEmpty(apiKey)
            ? []
            : [new KeyValuePair<string, string>("Authorization", $"Bearer {apiKey}")];

    /// <summary>Serializes a request into the provider's wire format.</summary>
    /// <remarks>
    /// The model is sent as the provider model id: the pool is routing, not a provider concern. The request
    /// always asks for a stream. The system prompt becomes the leading system message, inline for alpha. Runs
    /// flatten to a message sequence in sequence order, and roles come from the item type.
    /// Tools and the tool choice are sent only when the request carries tools.
    /// </remarks>
    /// <returns>The serialized request body. Never null.</returns>
    /// <exception cref="InvalidOperationException">A binary content part carries no resolved bytes.</exception>
    /// <exception cref="NotSupportedException">A content part carries a type the adapter does not map.</exception>
    /// <exception cref="JsonException">A tool's parameter schema is not valid JSON.</exception>
    public string SerializeRequest(LlmInferenceRequest request)
    {
        JsonObject root = new()
        {
            ["model"] = request.Model.ProviderModelId,
            ["stream"] = true
        };

        JsonArray messages = SerializeMessages(request);
        root["messages"] = messages;

        if (request.Parameters is { } parameters)
        {
            if (parameters.Temperature is { } temperature)
                root["temperature"] = temperature;

            if (parameters.MaxTokens is { } maxTokens)
                root["max_tokens"] = maxTokens;
        }

        if (request.Tools is { } tools && tools.Count > 0)
        {
            JsonArray toolsArray = new();
            foreach (ToolDescriptor tool in tools)
                toolsArray.Add(SerializeTool(tool));

            root["tools"] = toolsArray;
            root["tool_choice"] = "auto";
        }

        _logger.LogDebug(
            "Serialized request for model {Model} with {MessageCount} messages",
            request.Model.ProviderModelId, messages.Count);

        return root.ToJsonString(JsonOptions);
    }

    /// <summary>Builds the message sequence: the leading system message, then each run's items in sequence order.</summary>
    /// <remarks>Runs are the turn boundary; items stay flat within a run.</remarks>
    private JsonArray SerializeMessages(LlmInferenceRequest request)
    {
        JsonArray messages = new();

        if (!string.IsNullOrEmpty(request.SystemPrompt))
            messages.Add(new JsonObject { ["role"] = "system", ["content"] = request.SystemPrompt });

        foreach (LlmContextRun run in request.LlmContext.Runs)
            AppendRunMessages(messages, run);

        return messages;
    }

    /// <summary>Appends one run's items as messages, attaching buffered reasoning to the assistant message it precedes.</summary>
    /// <remarks>
    /// Thinking is a flat item, but the provider wants prior reasoning attached to the assistant message it
    /// belongs to rather than as its own message, so a thinking item is buffered and attached to the next
    /// assistant-role message as the reasoning content field. The LLM node emits its thinking-completed event
    /// before its inference-completed event, so the thinking item precedes its assistant message in sequence
    /// order.
    /// Reasoning content is valid only on an assistant message, so reasoning not followed by one, from a run
    /// that ended early or an interleaving that broke the association, is dropped rather than mis-attached.
    /// </remarks>
    private void AppendRunMessages(JsonArray messages, LlmContextRun run)
    {
        string? pendingReasoning = null;

        foreach (LlmContextItem item in run.Items)
        {
            if (item.Type == LlmContextItemTypes.Thinking)
            {
                pendingReasoning = AppendReasoning(pendingReasoning, item);
                continue;
            }

            string? role = RoleFor(item.Type);
            if (role is null)
            {
                _logger.LogDebug("Dropping LlmContext item of type {ItemType}: no provider role", item.Type);
                continue;
            }

            string? reasoning = role == "assistant" ? pendingReasoning : null;
            if (pendingReasoning is not null && reasoning is null)
                _logger.LogDebug("Dropping reasoning not followed by an assistant message in run {RunId}", run.RunId);

            pendingReasoning = null;
            messages.Add(SerializeItem(item, role, reasoning));
        }

        if (pendingReasoning is not null)
            _logger.LogDebug("Dropping trailing reasoning with no following assistant message in run {RunId}", run.RunId);
    }

    /// <summary>Accumulates an item's text parts into the run's pending reasoning.</summary>
    /// <remarks>Multiple thinking items, from a thinking trace split across events, concatenate.</remarks>
    private static string AppendReasoning(string? current, LlmContextItem item)
    {
        StringBuilder text = new(current ?? string.Empty);
        foreach (ContentPart part in item.Content)
            if (part.Text is { } partText)
                text.Append(partText);

        return text.ToString();
    }

    /// <summary>Maps an item type to a provider role.</summary>
    /// <remarks>
    /// An unknown type maps to null and its item is dropped. The tool-call and tool-result roles are the
    /// intended mapping, but the tool message construction is a placeholder: no tool node exists yet.
    /// </remarks>
    /// <returns>The provider role, or null when the item type has no role.</returns>
    private static string? RoleFor(string itemType) => itemType switch
    {
        LlmContextItemTypes.UserInput => "user",
        LlmContextItemTypes.AssistantResponse => "assistant",
        LlmContextItemTypes.ToolCall => "assistant",
        LlmContextItemTypes.ToolResult => "tool",
        _ => null
    };

    /// <summary>Serializes one item as one message.</summary>
    /// <remarks>
    /// Reasoning content rides the message when the run carried a preceding thinking item. The field carries
    /// prior reasoning on an assistant message.
    /// </remarks>
    private JsonNode SerializeItem(LlmContextItem item, string role, string? reasoning)
    {
        JsonObject msg = new() { ["role"] = role };

        JsonArray parts = new();
        foreach (ContentPart part in item.Content)
            parts.Add(SerializeContentPart(part));

        msg["content"] = parts;

        if (reasoning is not null)
            msg["reasoning_content"] = reasoning;

        return msg;
    }

    /// <summary>Serializes one resolved content part into the provider's shape for its type.</summary>
    /// <remarks>
    /// A resolved part serializes directly: text as text, binary as a base64 data URI, because the extractor
    /// resolved the bytes. The audio and video envelopes are placeholders: no binary content producer exists
    /// yet.
    /// </remarks>
    /// <exception cref="NotSupportedException">The part carries a type the adapter does not map.</exception>
    private JsonNode SerializeContentPart(ContentPart part) => part.Type switch
    {
        ContentPartType.Text => new JsonObject { ["type"] = "text", ["text"] = part.Text ?? string.Empty },
        ContentPartType.Image => SerializeBinaryPart("image_url", part),
        ContentPartType.Audio => SerializeBinaryPart("input_audio", part),
        ContentPartType.Video => SerializeBinaryPart("video_url", part),
        _ => UnsupportedContentType(part)
    };

    /// <summary>Serializes a resolved binary part as the provider's envelope carrying a base64 data URI.</summary>
    /// <remarks>The envelope key equals the content type.</remarks>
    /// <exception cref="InvalidOperationException">The part carries no resolved bytes.</exception>
    private JsonNode SerializeBinaryPart(string envelopeKey, ContentPart part)
    {
        if (part.Bytes is not { } bytes)
        {
            _logger.LogError("Binary content part {ContentType} carries no resolved bytes", part.Type);
            throw new InvalidOperationException($"Binary content part '{part.Type}' carries no resolved bytes.");
        }

        string mediaType = part.MediaType ?? "application/octet-stream";
        string dataUri = $"data:{mediaType};base64,{Convert.ToBase64String(bytes.Span)}";
        return new JsonObject { ["type"] = envelopeKey, [envelopeKey] = new JsonObject { ["url"] = dataUri } };
    }

    /// <summary>Logs and rejects a content part whose type the adapter does not map.</summary>
    /// <exception cref="NotSupportedException">Always. The part carries an unmapped type.</exception>
    private JsonNode UnsupportedContentType(ContentPart part)
    {
        _logger.LogError("Content type {ContentType} is not supported by the OpenAI adapter", part.Type);
        throw new NotSupportedException($"Content type '{part.Type}' is not supported by the OpenAI adapter.");
    }

    /// <summary>Serializes one tool definition as a function the model may call.</summary>
    /// <remarks>The description and the parameter schema are sent only when the definition carries them.</remarks>
    private static JsonNode SerializeTool(ToolDescriptor tool)
    {
        JsonObject function = new() { ["name"] = tool.ToolName };

        function["description"] = tool.Description;

        if (tool.Parameters is { Count: > 0 })
            function["parameters"] = SerializeParameterSchema(tool.Parameters);

        return new JsonObject
        {
            ["type"] = "function",
            ["function"] = function
        };
    }

    /// <summary>Serializes the declared parameters as the JSON schema object the provider expects.</summary>
    /// <remarks>A declared parameter becomes one property, and a required declaration also joins the required list.</remarks>
    private static JsonObject SerializeParameterSchema(IReadOnlyList<ToolParameterDeclaration> declarations)
    {
        JsonObject properties = new();
        JsonArray required = new();

        foreach (ToolParameterDeclaration declaration in declarations)
        {
            properties[declaration.ParameterName] = new JsonObject
            {
                ["type"] = JsonSchemaType(Type.GetType(declaration.ValueType, throwOnError: true)!),
                ["description"] = declaration.Description
            };

            if (declaration.Required)
                required.Add(declaration.ParameterName);
        }

        return new JsonObject
        {
            ["type"] = "object",
            ["properties"] = properties,
            ["required"] = required
        };
    }

    /// <summary>Maps a declared parameter value type to its JSON schema type.</summary>
    private static string JsonSchemaType(Type valueType)
    {
        if (valueType == typeof(string))
            return "string";

        if (valueType == typeof(bool))
            return "boolean";

        if (valueType == typeof(int) || valueType == typeof(long))
            return "integer";

        return "number";
    }

    /// <summary>Reads a provider's streaming response into the canonical result.</summary>
    /// <remarks>
    /// Reads server-sent event lines from the chat-completions stream. Content tokens go to the "response"
    /// channel of the content stream and reasoning tokens go to the "thinking" channel. Reasoning is read from
    /// the reasoning content field, falling back to the reasoning field.
    /// The result carries its parts in the order the provider streamed them: a run of content tokens becomes a
    /// content part, a run of reasoning tokens a reasoning part, and each tool call a tool call part.
    /// Tool calls stream as fragments: the id and the function name arrive on the first fragment for an index,
    /// and the argument JSON arrives in pieces across the fragments that follow. Fragments accumulate by index
    /// and assemble into tool call parts when the stream ends.
    /// Reading ends at the done marker or at the end of the stream, and a stream that ends without a finish
    /// reason yields a null finish reason.
    /// </remarks>
    /// <returns>The parsed result. The result carries its parts in arrival order and, when the provider supplies it, a finish reason.</returns>
    /// <exception cref="JsonException">A data line is not valid JSON.</exception>
    /// <exception cref="OperationCanceledException">The read is cancelled.</exception>
    public async Task<InferenceResult> ParseStreamingResponseAsync(
        StreamReader reader,
        IContentStream? contentStream,
        CancellationToken cancellationToken)
    {
        PartAccumulator parts = new();
        SortedDictionary<int, PendingToolCall> pendingToolCalls = new();
        string? finishReason = null;

        while (true)
        {
            string? line = await reader.ReadLineAsync(cancellationToken);
            if (line is null)
                break;

            if (line.Length == 0 || !line.StartsWith("data: ", StringComparison.Ordinal))
                continue;

            string data = line["data: ".Length..];
            if (data == "[DONE]")
                break;

            using JsonDocument chunk = JsonDocument.Parse(data);

            if (!chunk.RootElement.TryGetProperty("choices", out JsonElement choices) || choices.GetArrayLength() == 0)
                continue;

            JsonElement choice = choices[0];

            if (choice.TryGetProperty("delta", out JsonElement delta))
            {
                if (TryReadText(delta, "content", out string contentToken))
                {
                    parts.AppendText(InferencePartKind.Content, contentToken);

                    if (contentStream is not null)
                        contentStream.GetChannel("response").WriteToken(contentToken);
                }

                // Reasoning models stream thinking tokens before content:
                // reasoning_content (Ollama), falling back to reasoning.
                if (TryReadText(delta, "reasoning_content", out string reasoningToken) ||
                    TryReadText(delta, "reasoning", out reasoningToken))
                {
                    parts.AppendText(InferencePartKind.Reasoning, reasoningToken);

                    if (contentStream is not null)
                        contentStream.GetChannel("thinking").WriteToken(reasoningToken);
                }

                if (delta.TryGetProperty("tool_calls", out JsonElement toolCallFragments) &&
                    toolCallFragments.ValueKind == JsonValueKind.Array)
                {
                    AppendToolCallFragments(pendingToolCalls, toolCallFragments);
                }
            }

            if (choice.TryGetProperty("finish_reason", out JsonElement finishElement) &&
                finishElement.ValueKind == JsonValueKind.String)
            {
                finishReason = finishElement.GetString();
            }
        }

        return new InferenceResult
        {
            Parts = parts.Complete(AssembleToolCalls(pendingToolCalls)),
            FinishReason = finishReason
        };
    }

    /// <summary>Accumulates one chunk's tool call fragments by index.</summary>
    /// <remarks>
    /// The index identifies the call a fragment belongs to. The id arrives on the first fragment for an index,
    /// while the function name and the argument JSON may arrive in pieces, so both concatenate in arrival order.
    /// A fragment without an index cannot be placed in any call and is dropped.
    /// </remarks>
    /// <param name="pendingToolCalls">The calls being assembled, keyed by index.</param>
    /// <param name="fragments">The chunk's tool call fragments.</param>
    private void AppendToolCallFragments(
        SortedDictionary<int, PendingToolCall> pendingToolCalls,
        JsonElement fragments)
    {
        foreach (JsonElement fragment in fragments.EnumerateArray())
        {
            if (fragment.ValueKind != JsonValueKind.Object ||
                !fragment.TryGetProperty("index", out JsonElement indexElement) ||
                !indexElement.TryGetInt32(out int index))
            {
                _logger.LogDebug("Dropping a tool call fragment that carries no index");
                continue;
            }

            if (!pendingToolCalls.TryGetValue(index, out PendingToolCall? pending))
            {
                pending = new PendingToolCall();
                pendingToolCalls[index] = pending;
            }

            if (TryReadText(fragment, "id", out string id))
                pending.Id ??= id;

            if (fragment.TryGetProperty("function", out JsonElement function) &&
                function.ValueKind == JsonValueKind.Object)
            {
                if (TryReadText(function, "name", out string name))
                    pending.Name.Append(name);

                if (TryReadText(function, "arguments", out string arguments))
                    pending.Arguments.Append(arguments);
            }
        }
    }

    /// <summary>Assembles the accumulated fragments into the result tool calls.</summary>
    /// <remarks>
    /// A fragment that never carried an id or a function name does not name a callable tool, so it is dropped
    /// rather than reported as an incomplete call.
    /// </remarks>
    /// <param name="pendingToolCalls">The calls accumulated from the stream, keyed by index.</param>
    /// <returns>The tool calls in index order, or null when the stream carried no tool call.</returns>
    private IReadOnlyList<ToolCall>? AssembleToolCalls(SortedDictionary<int, PendingToolCall> pendingToolCalls)
    {
        if (pendingToolCalls.Count == 0)
            return null;

        List<ToolCall> toolCalls = new(pendingToolCalls.Count);

        foreach (KeyValuePair<int, PendingToolCall> entry in pendingToolCalls)
        {
            PendingToolCall pending = entry.Value;
            string? id = pending.Id;

            if (string.IsNullOrEmpty(id) || pending.Name.Length == 0)
            {
                _logger.LogDebug(
                    "Dropping the tool call at index {ToolCallIndex}: the stream carried no id or no function name",
                    entry.Key);
                continue;
            }

            toolCalls.Add(new ToolCall
            {
                Kind = InferencePartKind.ToolCall,
                Id = id,
                Name = pending.Name.ToString(),
                Arguments = pending.Arguments.Length > 0 ? pending.Arguments.ToString() : null
            });
        }

        return toolCalls.Count > 0 ? toolCalls : null;
    }

    /// <summary>Reads a string-valued property from a JSON object.</summary>
    /// <returns>True when the property is present and holds a string; false when it is absent or holds another kind.</returns>
    private static bool TryReadText(JsonElement element, string propertyName, out string value)
    {
        if (element.TryGetProperty(propertyName, out JsonElement property) &&
            property.ValueKind == JsonValueKind.String)
        {
            value = property.GetString() ?? string.Empty;
            return true;
        }

        value = string.Empty;
        return false;
    }

    /// <summary>Accumulates streamed tokens into result parts, keeping the order they arrived in.</summary>
    /// <remarks>
    /// A token extends the part at the end of the list when that part carries the same kind, so a run of tokens
    /// of one kind settles into a single part. A token of another kind starts a new part, which is what makes the
    /// part list follow arrival order rather than grouping by kind.
    /// </remarks>
    private sealed class PartAccumulator
    {
        private readonly List<(InferencePartKind Kind, StringBuilder Text)> _runs = [];

        /// <summary>Appends a streamed token to the part it belongs to, starting a part when the kind changes.</summary>
        /// <remarks>
        /// An empty token carries nothing and returns before it can start a part. Providers send an empty content
        /// field on reasoning chunks, and a part boundary there would split one run into alternating parts.
        /// </remarks>
        /// <param name="kind">The kind of part the token belongs to.</param>
        /// <param name="token">The token to append.</param>
        public void AppendText(InferencePartKind kind, string token)
        {
            if (token.Length == 0)
                return;

            if (_runs.Count > 0 && _runs[^1].Kind == kind)
            {
                _runs[^1].Text.Append(token);
                return;
            }

            StringBuilder text = new(token);
            _runs.Add((kind, text));
        }

        /// <summary>Completes the accumulated parts, followed by the assembled tool calls.</summary>
        /// <remarks>
        /// Tool calls are the one part that cannot settle as it arrives: a call is only named once its last
        /// fragment lands, so the calls follow the streamed text as one block.
        /// </remarks>
        /// <param name="toolCalls">The tool calls assembled from the stream, or null when it carried none.</param>
        /// <returns>The result's parts in arrival order. Never null; empty when the stream carried no part.</returns>
        public IReadOnlyList<IInferencePart> Complete(IReadOnlyList<ToolCall>? toolCalls)
        {
            List<IInferencePart> parts = new(_runs.Count + (toolCalls?.Count ?? 0));

            foreach ((InferencePartKind kind, StringBuilder text) in _runs)
            {
                parts.Add(new ContentPart
                {
                    Kind = kind,
                    Type = ContentPartType.Text,
                    Text = text.ToString()
                });
            }

            if (toolCalls is not null)
                parts.AddRange(toolCalls);

            return parts;
        }
    }

    /// <summary>One tool call being assembled from stream fragments.</summary>
    /// <remarks>
    /// The id arrives once, on the first fragment for the call's index. The function name and the argument JSON
    /// may each arrive in pieces, so both accumulate in arrival order.
    /// </remarks>
    private sealed class PendingToolCall
    {
        /// <summary>The provider's id for the call, or null until a fragment carries it.</summary>
        public string? Id { get; set; }

        /// <summary>The function name, accumulated across fragments.</summary>
        public StringBuilder Name { get; } = new();

        /// <summary>The argument JSON, accumulated across fragments.</summary>
        public StringBuilder Arguments { get; } = new();
    }
}
