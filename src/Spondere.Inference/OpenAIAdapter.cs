using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Spondere.Abstractions.Capabilities.Interfaces;
using Spondere.Abstractions.Content;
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
    /// always asks for a stream and always asks the provider to include usage on the final chunk. The system
    /// prompt becomes the leading system message, inline for alpha. Runs flatten to a message sequence in
    /// sequence order, and roles come from the item type.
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
        root["stream_options"] = new JsonObject { ["include_usage"] = true };

        JsonArray messages = SerializeMessages(request);
        root["messages"] = messages;

        if (request.Parameters is { } parameters)
        {
            if (parameters.Temperature is { } temperature)
                root["temperature"] = temperature;

            if (parameters.MaxTokens is { } maxTokens)
                root["max_tokens"] = maxTokens;

            if (parameters.TopP is { } topP)
                root["top_p"] = topP;

            if (parameters.TopK is { } topK)
                root["top_k"] = topK;

            if (parameters.PresencePenalty is { } presencePenalty)
                root["presence_penalty"] = presencePenalty;

            if (parameters.FrequencyPenalty is { } frequencyPenalty)
                root["frequency_penalty"] = frequencyPenalty;

            if (parameters.Thinking is { } thinking)
                root["reasoning_effort"] = ThinkingEffort(thinking);
        }

        if (request.Tools is { } tools && tools.Count > 0)
        {
            JsonArray toolsArray = new();
            foreach (ToolDescriptor tool in tools)
                toolsArray.Add(SerializeTool(tool));

            root["tools"] = toolsArray;
            root["tool_choice"] = request.ToolChoice?.Value ?? "auto";
        }

        _logger.LogDebug(
            "Serialized request for model {Model} with {MessageCount} messages",
            request.Model.ProviderModelId, messages.Count);

        return root.ToJsonString(JsonOptions);
    }

    /// <summary>Maps the canonical reasoning level onto the provider's effort values. Max is sent as high, the highest level the provider honors.</summary>
    private static string ThinkingEffort(ThinkingLevel thinking) => thinking switch
    {
        ThinkingLevel.None => "none",
        ThinkingLevel.Low => "low",
        ThinkingLevel.Medium => "medium",
        ThinkingLevel.High => "high",
        ThinkingLevel.Max => "max",
        _ => throw new ArgumentOutOfRangeException(nameof(thinking), thinking, "Unknown thinking level."),
    };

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
    /// One model completion produces one assistant message: its content parts, its parallel tool calls, and
    /// its reasoning ride the same message. The buffer flushes when a non-assistant item arrives or the run
    /// ends; the tool results that follow become tool messages, each carrying the tool call id it answers.
    /// </remarks>
    private void AppendRunMessages(JsonArray messages, LlmContextRun run)
    {
        string? pendingReasoning = null;
        List<InferenceContentPart> pendingContent = [];
        List<LlmContextItem> pendingToolCalls = [];

        foreach (LlmContextItem item in run.Items)
        {
            if (item.Type == LlmContextItemTypes.Thinking)
            {
                pendingReasoning = AppendReasoning(pendingReasoning, item);
                continue;
            }

            if (item.Type == LlmContextItemTypes.AssistantResponse)
            {
                pendingContent.AddRange(item.Content);
                continue;
            }

            if (item.Type == LlmContextItemTypes.ToolCall)
            {
                pendingToolCalls.Add(item);
                continue;
            }

            FlushAssistant(messages, pendingContent, pendingToolCalls, ref pendingReasoning);

            string? role = RoleFor(item.Type);
            if (role is null)
            {
                _logger.LogWarning("Dropping LlmContext item of type {ItemType} at sequence {Seq}: no provider role", item.Type, item.Seq);
                continue;
            }

            JsonNode? serialized = SerializeItem(item, role);
            if (serialized is not null)
                messages.Add(serialized);
        }

        FlushAssistant(messages, pendingContent, pendingToolCalls, ref pendingReasoning);

        if (pendingReasoning is not null)
            _logger.LogDebug("Dropping trailing reasoning with no following assistant message in run {RunId}", run.RunId);
    }

    /// <summary>Emits the buffered assistant turn as one assistant message.</summary>
    /// <remarks>
    /// One model completion produces at most one assistant message, carrying whatever that completion produced:
    /// the content parts, the parallel tool calls, and the reasoning, all on the same message. The buffer
    /// flushes when a non-assistant item arrives or the run ends. Reasoning with no content and no tool call
    /// to attach to is dropped rather than emitted as an empty message.
    /// </remarks>
    private void FlushAssistant(
        JsonArray messages,
        List<InferenceContentPart> pendingContent,
        List<LlmContextItem> pendingToolCalls,
        ref string? pendingReasoning)
    {
        JsonArray toolCalls = new();
        foreach (LlmContextItem item in pendingToolCalls)
        {
            if (SerializeToolCall(item) is { } call)
                toolCalls.Add(call);
        }

        pendingToolCalls.Clear();

        if (pendingContent.Count == 0 && toolCalls.Count == 0)
        {
            if (pendingReasoning is not null)
                _logger.LogDebug("Dropping reasoning: no assistant content or tool call to attach it to");
            pendingContent.Clear();
            pendingReasoning = null;
            return;
        }

        JsonObject message = new() { ["role"] = "assistant" };

        if (pendingContent.Count > 0)
        {
            JsonArray parts = new();
            foreach (InferenceContentPart part in pendingContent)
                parts.Add(SerializeContentPart(part));

            message["content"] = parts;
        }
        else
        {
            message["content"] = null;
        }

        pendingContent.Clear();

        if (toolCalls.Count > 0)
            message["tool_calls"] = toolCalls;

        if (pendingReasoning is not null)
        {
            message["reasoning_content"] = pendingReasoning;
            pendingReasoning = null;
        }

        messages.Add(message);
    }

    /// <summary>Serializes one tool call item as a provider tool_calls entry.</summary>
    /// <remarks>
    /// The arguments ride the item's properties as a JSON string and are passed through verbatim; an absent
    /// argument set becomes an empty object, which is the provider's representation of a call with no arguments.
    /// </remarks>
    /// <returns>The tool call entry, or null when the item carries no id or no name.</returns>
    private JsonNode? SerializeToolCall(LlmContextItem item)
    {
        string? id = TryGetString(item.Properties, "tool_call_id");
        string? name = TryGetString(item.Properties, "tool_name");

        if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(name))
        {
            _logger.LogWarning(
                "Dropping a tool call item with no tool_call_id or tool_name at sequence {Seq}",
                item.Seq);
            return null;
        }

        string arguments = TryGetString(item.Properties, "arguments") ?? "{}";

        return new JsonObject
        {
            ["id"] = id,
            ["type"] = "function",
            ["function"] = new JsonObject
            {
                ["name"] = name,
                ["arguments"] = arguments
            }
        };
    }

    /// <summary>Accumulates an item's text parts into the run's pending reasoning.</summary>
    /// <remarks>Multiple thinking items, from a thinking trace split across events, concatenate.</remarks>
    private static string AppendReasoning(string? current, LlmContextItem item)
    {
        StringBuilder text = new(current ?? string.Empty);
        foreach (InferenceContentPart part in item.Content)
            if (part.Entry.Text is { } partText)
                text.Append(partText);

        return text.ToString();
    }

    /// <summary>Maps an item type to a provider role.</summary>
    /// <remarks>
    /// A superseded-context item maps to the assistant role, so a compaction summary reaches the model.
    /// An unknown type maps to null and its item is dropped. Tool call items are handled separately, merged
    /// into one assistant message carrying a tool_calls array.
    /// </remarks>
    /// <returns>The provider role, or null when the item type has no role.</returns>
    private static string? RoleFor(string itemType) => itemType switch
    {
        LlmContextItemTypes.UserInput => "user",
        LlmContextItemTypes.AssistantResponse => "assistant",
        LlmContextItemTypes.ToolResult => "tool",
        LlmContextItemTypes.SupersededContext => "assistant",
        _ => null
    };

    /// <summary>Serializes one item as one message.</summary>
    /// <remarks>
    /// Assistant items do not reach here: they are buffered and flushed as one message by
    /// <see cref="FlushAssistant"/>. A tool message carries the tool call id it answers, which the provider
    /// requires. A tool message's content is one plain string when the result carries text only, and a part
    /// array when it carries a binary part.
    /// </remarks>
    private JsonNode? SerializeItem(LlmContextItem item, string role)
    {
        JsonObject msg = new() { ["role"] = role };

        if (role == "tool")
        {
            string? toolCallId = TryGetString(item.Properties, "tool_call_id");
            if (string.IsNullOrEmpty(toolCallId))
            {
                _logger.LogWarning(
                    "Dropping a tool result item with no tool_call_id at sequence {Seq}",
                    item.Seq);
                return null;
            }

            msg["tool_call_id"] = toolCallId;
            msg["content"] = SerializeToolContent(item);
        }
        else
        {
            JsonArray parts = new();
            foreach (InferenceContentPart part in item.Content)
                parts.Add(SerializeContentPart(part));

            msg["content"] = parts;
        }

        return msg;
    }

    /// <summary>Serializes a tool result's content as one plain string, or as a part array when it carries a binary part.</summary>
    /// <remarks>
    /// A text-only result serializes as one string, the form every provider accepts for a tool message.
    /// A result that carries a binary part serializes as a part array, because a plain string cannot carry the part.
    /// </remarks>
    /// <param name="item">The tool result item whose content to serialize.</param>
    /// <returns>The content as a string value, or as an array of serialized parts.</returns>
    /// <exception cref="InvalidOperationException">A binary part carries no resolved bytes.</exception>
    /// <exception cref="NotSupportedException">A part carries a type the adapter does not map.</exception>
    private JsonNode SerializeToolContent(LlmContextItem item)
    {
        if (!CarriesBinaryPart(item))
            return PlainTextContent(item);

        JsonArray parts = new();
        foreach (InferenceContentPart part in item.Content)
            parts.Add(SerializeContentPart(part));

        return parts;
    }

    /// <summary>Reports whether the item carries a binary content part.</summary>
    /// <param name="item">The item to inspect.</param>
    /// <returns>True when a part's media type is not text; false otherwise.</returns>
    private static bool CarriesBinaryPart(LlmContextItem item)
    {
        foreach (InferenceContentPart part in item.Content)
            if (part.Entry.ContentInfo.MediaType != MediaType.Text)
                return true;

        return false;
    }

    /// <summary>Reads the item's text parts as one plain string.</summary>
    /// <remarks>Only called for a result that carries no binary part, so every part contributes its text.</remarks>
    private static string PlainTextContent(LlmContextItem item)
    {
        StringBuilder text = new();
        foreach (InferenceContentPart part in item.Content)
            if (part.Entry.Text is { } partText)
                text.Append(partText);

        return text.ToString();
    }

    /// <summary>Reads a string value from an item's properties bag.</summary>
    /// <remarks>Values arriving from JSON deserialize as JsonElement; values set in memory may be strings. Both are accepted.</remarks>
    private static string? TryGetString(IReadOnlyDictionary<string, object?>? properties, string key)
    {
        if (properties is null || !properties.TryGetValue(key, out object? value) || value is null)
            return null;

        return value switch
        {
            string text => text,
            JsonElement element => element.ValueKind == JsonValueKind.String ? element.GetString() : element.GetRawText(),
            _ => value.ToString()
        };
    }

    /// <summary>Serializes one resolved content part into the provider's shape for its type.</summary>
    /// <remarks>
    /// A resolved part serializes directly: text as text, binary as a base64 data URI, because the extractor
    /// resolved the bytes. The audio and video envelopes are placeholders: no binary content producer exists
    /// yet.
    /// </remarks>
    /// <exception cref="NotSupportedException">The part carries a type the adapter does not map.</exception>
    private JsonNode SerializeContentPart(InferenceContentPart part) => part.Entry.ContentInfo.MediaType switch
    {
        MediaType.Text => new JsonObject { ["type"] = "text", ["text"] = part.Entry.Text ?? string.Empty },
        MediaType.Image => SerializeBinaryPart("image_url", part),
        MediaType.Audio => SerializeBinaryPart("input_audio", part),
        MediaType.Video => SerializeBinaryPart("video_url", part),
        _ => UnsupportedContentType(part)
    };

    /// <summary>Serializes a resolved binary part as the provider's envelope carrying a base64 data URI.</summary>
    /// <remarks>
    /// The full MIME type comes from <see cref="ContentClassifier.BinaryMimeType"/>, derived from the content's media
    /// type and file format. The envelope key equals the content type.
    /// </remarks>
    /// <exception cref="InvalidOperationException">The part carries no resolved bytes.</exception>
    private JsonNode SerializeBinaryPart(string envelopeKey, InferenceContentPart part)
    {
        if (part.Entry.Bytes is not { } bytes)
        {
            _logger.LogError("Binary content part {ContentType} carries no resolved bytes", part.Entry.ContentInfo.MediaType);
            throw new InvalidOperationException($"Binary content part '{part.Entry.ContentInfo.MediaType}' carries no resolved bytes.");
        }

        string fileFormat = part.Entry.ContentInfo.FileFormat ?? "octet-stream";
        string mimeType = ContentClassifier.BinaryMimeType(part.Entry.ContentInfo.MediaType, fileFormat);
        string dataUri = $"data:{mimeType};base64,{Convert.ToBase64String(bytes.Span)}";
        return new JsonObject { ["type"] = envelopeKey, [envelopeKey] = new JsonObject { ["url"] = dataUri } };
    }

    /// <summary>Logs and rejects a content part whose type the adapter does not map.</summary>
    /// <exception cref="NotSupportedException">Always. The part carries an unmapped type.</exception>
    private JsonNode UnsupportedContentType(InferenceContentPart part)
    {
        _logger.LogError("Content type {ContentType} is not supported by the OpenAI adapter", part.Entry.ContentInfo.MediaType);
        throw new NotSupportedException($"Content type '{part.Entry.ContentInfo.MediaType}' is not supported by the OpenAI adapter.");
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
            properties[declaration.ParameterName] = SerializeParameter(declaration);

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

    /// <summary>Serializes one parameter declaration as its schema object.</summary>
    /// <remarks>
    /// An <c>"array"</c>-valued declaration emits <c>type: array</c> with an <c>items</c> object schema built
    /// from its children: <c>type: object</c>, one property per child, and a required list of the children that
    /// are required. Any other declaration maps its CLR value type through <see cref="JsonSchemaType"/>.
    /// A scalar declaration whose value type cannot be mapped throws.
    /// </remarks>
    /// <param name="declaration">The parameter to serialize.</param>
    /// <returns>The parameter's JSON schema object. Never null.</returns>
    private static JsonObject SerializeParameter(ToolParameterDeclaration declaration)
    {
        if (string.Equals(declaration.ValueType, "array", StringComparison.Ordinal))
        {
            return new JsonObject
            {
                ["type"] = "array",
                ["description"] = declaration.Description,
                ["items"] = SerializeParameterSchema(declaration.Children ?? [])
            };
        }

        return new JsonObject
        {
            ["type"] = JsonSchemaType(Type.GetType(declaration.ValueType, throwOnError: true)!),
            ["description"] = declaration.Description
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
    /// Usage rides on its own chunk, ahead of or on the final content chunk; it is read from the chunk root,
    /// not from a choice. Reading ends at the done marker or at the end of the stream, and a stream that ends
    /// without a finish reason yields a null finish reason.
    /// </remarks>
    /// <returns>The parsed result. The result carries its parts in arrival order, and, when the provider supplies them, a finish reason and usage.</returns>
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
        InferenceUsage? usage = null;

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

            if (chunk.RootElement.TryGetProperty("usage", out JsonElement usageElement))
                usage = ReadUsage(usageElement);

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

        IReadOnlyList<ToolCall>? toolCalls = AssembleToolCalls(pendingToolCalls);

        if (toolCalls is null && string.Equals(finishReason, "tool_calls", StringComparison.Ordinal))
            _logger.LogWarning("The provider reported a finish reason of tool_calls, but the stream carried no tool call fragments");

        return new InferenceResult
        {
            Parts = parts.Complete(toolCalls),
            FinishReason = finishReason,
            Usage = usage
        };
    }

    /// <summary>Maps the provider's usage object onto the canonical shape.</summary>
    /// <remarks>
    /// Input, output, and total are always present in the provider's usage object.
    /// Cached input tokens arrive under prompt_tokens_details. Reasoning tokens
    /// arrive under completion_tokens_details.
    /// </remarks>
    /// <param name="usage">The provider's usage JSON object.</param>
    /// <returns>The normalized usage. Never null.</returns>
    private static InferenceUsage ReadUsage(JsonElement usage)
    {
        int inputTokens = usage.TryGetProperty("prompt_tokens", out JsonElement promptTokens) && promptTokens.ValueKind == JsonValueKind.Number
            ? promptTokens.GetInt32() : 0;
        int outputTokens = usage.TryGetProperty("completion_tokens", out JsonElement completionTokens) && completionTokens.ValueKind == JsonValueKind.Number
            ? completionTokens.GetInt32() : 0;
        int totalTokens = usage.TryGetProperty("total_tokens", out JsonElement totalTokensElement) && totalTokensElement.ValueKind == JsonValueKind.Number
            ? totalTokensElement.GetInt32() : inputTokens + outputTokens;

        int? cachedInputTokens = null;
        if (usage.TryGetProperty("prompt_tokens_details", out JsonElement promptTokensDetails) &&
            promptTokensDetails.TryGetProperty("cached_tokens", out JsonElement cachedTokens) &&
            cachedTokens.ValueKind == JsonValueKind.Number)
        {
            cachedInputTokens = cachedTokens.GetInt32();
        }

        int? reasoningTokens = null;
        if (usage.TryGetProperty("completion_tokens_details", out JsonElement completionTokensDetails) &&
            completionTokensDetails.TryGetProperty("reasoning_tokens", out JsonElement reasoningTokensElement) &&
            reasoningTokensElement.ValueKind == JsonValueKind.Number)
        {
            reasoningTokens = reasoningTokensElement.GetInt32();
        }

        return new InferenceUsage
        {
            InputTokens = inputTokens,
            OutputTokens = outputTokens,
            TotalTokens = totalTokens,
            CachedInputTokens = cachedInputTokens,
            ReasoningTokens = reasoningTokens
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
    /// A call that never carried a function name does not name a callable tool and is dropped. A call with a
    /// name but no id is kept: the id is synthesized, because some OpenAI-compatible servers omit it.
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

            if (pending.Name.Length == 0)
            {
                _logger.LogWarning(
                    "Dropping the tool call at index {ToolCallIndex}: the stream carried no function name",
                    entry.Key);
                continue;
            }

            if (string.IsNullOrEmpty(id))
            {
                id = $"call_{Guid.NewGuid():N}";
                _logger.LogWarning(
                    "The stream carried no id for the tool call at index {ToolCallIndex}; synthesized {ToolCallId}",
                    entry.Key, id);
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
                parts.Add(new InferenceContentPart
                {
                    Kind = kind,
                    Entry = ContentEntry.FromText(text.ToString())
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
