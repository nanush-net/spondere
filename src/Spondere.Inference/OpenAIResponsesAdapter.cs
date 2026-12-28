using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Spondere.Abstractions.Capabilities.Interfaces;
using Spondere.Abstractions.Content;
using Spondere.Abstractions.Inference;
using Spondere.Abstractions.Types.Resources;
using Spondere.Abstractions.Tools;
using Microsoft.Extensions.Logging;

namespace Spondere.Inference;

/// <summary>Which request profile the Responses adapter emits.</summary>
/// <remarks>
/// Both profiles speak the same wire format against <c>POST /v1/responses</c>. They differ only in what the
/// request may carry. <see cref="Standard"/> emits the full parameter set for an API-key account.
/// <see cref="Siwc"/> emits the restricted set a Sign in with ChatGPT plan-backed account is allowed: the
/// provider rejects the rest, so the adapter omits them and logs a warning naming what it dropped.
/// The profile is fixed at construction and never varies per request.
/// </remarks>
public enum ResponsesApiProfile
{
    /// <summary>An API-key account against the general Responses API.</summary>
    Standard,

    /// <summary>A Sign in with ChatGPT plan-backed account. Carries the restricted parameter set.</summary>
    Siwc,
}

/// <summary>Translates between Spondere's canonical request and result shapes and the OpenAI Responses API.</summary>
/// <remarks>
/// Targets <c>POST /v1/responses</c>. The request always carries <c>stream:true</c>, <c>store:false</c>, and
/// <c>include: ["reasoning.encrypted_content"]</c> so encrypted reasoning can be replayed on later turns.
/// Reasoning blobs arrive as parts marked with <see cref="EncryptedReasoning.FileFormat"/> and never reach the
/// user-facing streams; they round-trip as <c>reasoning</c> input items on the next request.
/// The stream ends at a terminal event (<c>response.completed</c>, <c>response.incomplete</c>, or
/// <c>response.failed</c>); there is no end sentinel. A stream that ends without one is a failure.
/// Under <see cref="ResponsesApiProfile.Siwc"/>, a failed or incomplete response throws; under
/// <see cref="ResponsesApiProfile.Standard"/>, a failed response throws and an incomplete one returns the
/// partial result with the provider's incomplete reason as the finish reason.
/// </remarks>
public sealed class OpenAIResponsesAdapter : IInferenceAdapter
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private static readonly HashSet<string> SiwcDroppedParameters = new(StringComparer.Ordinal)
    {
        "temperature", "top_p", "max_output_tokens",
    };

    private readonly ILogger<OpenAIResponsesAdapter> _logger;
    private readonly ResponsesApiProfile _profile;

    /// <summary>Creates the adapter for one profile.</summary>
    /// <param name="logger">The logger.</param>
    /// <param name="profile">The request profile this instance emits, fixed for its lifetime.</param>
    public OpenAIResponsesAdapter(ILogger<OpenAIResponsesAdapter> logger, ResponsesApiProfile profile)
    {
        _logger = logger;
        _profile = profile;
    }

    /// <summary>The provider's API path, appended to the endpoint URL.</summary>
    public string RequestPath => "/v1/responses";

    /// <summary>Builds the provider's authentication headers.</summary>
    /// <param name="apiKey">The bearer credential, or null when the endpoint has none.</param>
    /// <returns>One authorization header, or an empty list when no credential was supplied.</returns>
    public IReadOnlyList<KeyValuePair<string, string>> RequestHeaders(string? apiKey)
    {
        if (string.IsNullOrEmpty(apiKey))
            return [];

        return [new KeyValuePair<string, string>("Authorization", $"Bearer {apiKey}")];
    }

    /// <summary>Serializes a request into the Responses API wire format for this adapter's profile.</summary>
    /// <remarks>
    /// The system prompt rides the top-level <c>instructions</c> field; no system-role message item is ever
    /// emitted. Every request carries <c>store:false</c> and <c>stream:true</c>. The SIWC profile omits the
    /// parameters the provider rejects for plan-backed accounts and logs a warning naming them. Encrypted
    /// reasoning items are emitted as <c>reasoning</c> input items ahead of the assistant message they belong to.
    /// </remarks>
    /// <exception cref="NotSupportedException">A content part carries a type the adapter does not map.</exception>
    public string SerializeRequest(LlmInferenceRequest request)
    {
        JsonObject root = new()
        {
            ["model"] = request.Model.ProviderModelId,
            ["stream"] = true,
            ["store"] = false,
            ["input"] = SerializeInput(request),
            ["include"] = new JsonArray("reasoning.encrypted_content"),
        };

        if (!string.IsNullOrWhiteSpace(request.SystemPrompt))
            root["instructions"] = request.SystemPrompt;

        ApplySamplingParameters(root, request.Parameters);

        if (request.Tools is { Count: > 0 } tools)
        {
            JsonArray toolsArray = new();
            foreach (ToolDescriptor tool in tools)
                toolsArray.Add(SerializeTool(tool));

            root["tools"] = toolsArray;
            root["tool_choice"] = request.ToolChoice?.Value ?? "auto";
        }

        _logger.LogDebug(
            "Serialized responses request for model {Model} with {ItemCount} input items",
            request.Model.ProviderModelId,
            ((JsonArray)root["input"]!).Count);

        return root.ToJsonString(JsonOptions);
    }

    /// <summary>Applies sampling parameters, honoring the profile's restrictions.</summary>
    /// <remarks>The SIWC profile drops its restricted parameters and logs a single warning naming them.</remarks>
    private void ApplySamplingParameters(JsonObject root, InferenceParameters? parameters)
    {
        if (parameters is null)
            return;

        List<string> dropped = [];

        if (_profile == ResponsesApiProfile.Standard)
        {
            if (parameters.Temperature is { } temperature)
                root["temperature"] = temperature;

            if (parameters.TopP is { } topP)
                root["top_p"] = topP;

            if (parameters.MaxTokens is { } maxTokens)
                root["max_output_tokens"] = maxTokens;
        }
        else
        {
            if (parameters.Temperature is not null)
                dropped.Add("temperature");
            if (parameters.TopP is not null)
                dropped.Add("top_p");
            if (parameters.MaxTokens is not null)
                dropped.Add("max_output_tokens");

            if (dropped.Count > 0)
                _logger.LogWarning(
                    "The SIWC request profile does not support {Parameters}; they were not sent.",
                    string.Join(", ", dropped));
        }

        if (parameters.PresencePenalty is not null || parameters.FrequencyPenalty is not null || parameters.TopK is not null)
            _logger.LogDebug("Ignoring presence_penalty, frequency_penalty, and top_k: the Responses API has no equivalent parameter");

        if (parameters.Thinking is { } thinking)
            root["reasoning"] = new JsonObject { ["effort"] = ThinkingEffort(thinking), ["summary"] = "detailed" };
    }

    /// <summary>Maps the canonical reasoning level onto the provider's effort values.</summary>
    private static string ThinkingEffort(ThinkingLevel thinking) => thinking switch
    {
        ThinkingLevel.None => "none",
        ThinkingLevel.Low => "low",
        ThinkingLevel.Medium => "medium",
        ThinkingLevel.High => "high",
        ThinkingLevel.Max => "max",
        _ => throw new ArgumentOutOfRangeException(nameof(thinking), thinking, "Unknown thinking level."),
    };

    /// <summary>Builds the <c>input</c> array from the context runs, in sequence order.</summary>
    /// <remarks>
    /// One item per message, tool call, tool result, or reasoning blob. Thinking items contribute only their
    /// encrypted reasoning parts, emitted as <c>reasoning</c> input items ahead of the assistant message that
    /// follows them. A reasoning item carries the thinking run's summary text as its <c>summary</c> array,
    /// which the provider requires; a blob with no summary text is dropped with a warning rather than sent.
    /// </remarks>
    private JsonArray SerializeInput(LlmInferenceRequest request)
    {
        JsonArray input = new();

        foreach (LlmContextRun run in request.LlmContext.Runs)
        {
            foreach (LlmContextItem item in run.Items)
                SerializeItem(input, item);
        }

        return input;
    }

    /// <summary>Appends one input item (or nothing) for a context item.</summary>
    private void SerializeItem(JsonArray input, LlmContextItem item)
    {
        switch (item.Type)
        {
            case LlmContextItemTypes.UserInput:
                input.Add(MessageItem("user", item.Content, outputText: false));
                break;

            case LlmContextItemTypes.AssistantResponse:
                input.Add(MessageItem("assistant", item.Content, outputText: true));
                break;

            case LlmContextItemTypes.SupersededContext:
                input.Add(MessageItem("assistant", item.Content, outputText: true));
                break;

            case LlmContextItemTypes.ToolCall:
                if (SerializeToolCall(item) is { } call)
                    input.Add(call);
                break;

            case LlmContextItemTypes.ToolResult:
                input.Add(SerializeToolResult(item));
                break;

            case LlmContextItemTypes.Thinking:
                foreach (IInferencePart part in item.Content)
                {
                    if (part is InferenceContentPart { Entry.ContentInfo.FileFormat: EncryptedReasoning.FileFormat } reasoningPart
                        && reasoningPart.Entry.Text is { } blob)
                    {
                        JsonArray summary = [];
                        foreach (IInferencePart summaryPart in item.Content)
                        {
                            if (summaryPart is InferenceContentPart summaryText
                                && summaryPart is not InferenceContentPart { Entry.ContentInfo.FileFormat: EncryptedReasoning.FileFormat }
                                && summaryText.Entry.Text is { } text)
                            {
                                summary.Add(new JsonObject { ["type"] = "summary_text", ["text"] = text });
                            }
                        }

                        if (summary.Count == 0)
                        {
                            _logger.LogWarning("Dropping a reasoning input item at sequence {Seq}: the provider returned encrypted reasoning without summary text, and the Responses API requires 'summary' on reasoning input items.", item.Seq);
                            continue;
                        }

                        input.Add(new JsonObject
                        {
                            ["type"] = "reasoning",
                            ["encrypted_content"] = blob,
                            ["summary"] = summary,
                        });
                    }
                }
                break;

            default:
                _logger.LogWarning("Dropping LlmContext item of type {ItemType} at sequence {Seq}: no Responses mapping", item.Type, item.Seq);
                break;
        }
    }

    /// <summary>Serializes a run of one role's parts as one message input item.</summary>
    private JsonObject MessageItem(string role, IReadOnlyList<InferenceContentPart> parts, bool outputText)
    {
        JsonArray content = new();
        foreach (InferenceContentPart part in parts)
        {
            if (part.Entry.ContentInfo.FileFormat == EncryptedReasoning.FileFormat)
                continue;

            content.Add(SerializeInputPart(part, outputText));
        }

        return new JsonObject
        {
            ["type"] = "message",
            ["role"] = role,
            ["content"] = content,
        };
    }

    /// <summary>Serializes one content part as an input content part.</summary>
    /// <exception cref="NotSupportedException">The part carries a type the adapter does not map.</exception>
    private JsonNode SerializeInputPart(InferenceContentPart part, bool outputText)
    {
        ContentInfo info = part.Entry.ContentInfo;

        if (info.MediaType == MediaType.Text)
        {
            return new JsonObject
            {
                ["type"] = outputText ? "output_text" : "input_text",
                ["text"] = part.Entry.Text ?? string.Empty,
            };
        }

        if (part.Entry.Bytes is not { } bytes)
            throw new InvalidOperationException($"Binary content part '{info.MediaType}' carries no resolved bytes.");

        string dataUri = DataUri(part);

        return info.MediaType switch
        {
            MediaType.Image => new JsonObject { ["type"] = "input_image", ["image_url"] = dataUri, ["detail"] = "auto" },
            MediaType.Audio => new JsonObject { ["type"] = "input_audio", ["audio_url"] = dataUri },
            MediaType.Video => throw new NotSupportedException("The Responses API has no video input part."),
            _ => new JsonObject { ["type"] = "input_file", ["file_data"] = dataUri, ["filename"] = info.FileName ?? "file" },
        };
    }

    private static string DataUri(InferenceContentPart part)
    {
        string fileFormat = part.Entry.ContentInfo.FileFormat ?? "octet-stream";
        string mimeType = Spondere.Abstractions.Content.ContentClassifier.BinaryMimeType(part.Entry.ContentInfo.MediaType, fileFormat);
        return $"data:{mimeType};base64,{Convert.ToBase64String(part.Entry.Bytes!.Value.Span)}";
    }

    /// <summary>Serializes a tool call item as a function_call input item.</summary>
    private JsonNode? SerializeToolCall(LlmContextItem item)
    {
        string? callId = TryGetString(item.Properties, "tool_call_id");
        string? name = TryGetString(item.Properties, "tool_name");

        if (string.IsNullOrEmpty(callId) || string.IsNullOrEmpty(name))
        {
            _logger.LogWarning(
                "Dropping a tool call item with no tool_call_id or tool_name at sequence {Seq}",
                item.Seq);
            return null;
        }

        return new JsonObject
        {
            ["type"] = "function_call",
            ["call_id"] = callId,
            ["name"] = name,
            ["arguments"] = TryGetString(item.Properties, "arguments") ?? "{}",
        };
    }

    /// <summary>Serializes a tool result item as a function_call_output input item.</summary>
    private JsonObject SerializeToolResult(LlmContextItem item)
    {
        string? callId = TryGetString(item.Properties, "tool_call_id");
        if (string.IsNullOrEmpty(callId))
            _logger.LogWarning("Tool result item at sequence {Seq} carries no tool_call_id", item.Seq);

        JsonNode output = SerializeToolResultOutput(item);

        JsonObject message = new()
        {
            ["type"] = "function_call_output",
            ["call_id"] = callId,
            ["output"] = output,
        };

        return message;
    }

    /// <summary>Serializes a tool result's content: a plain string when text-only, else a part array.</summary>
    private JsonNode SerializeToolResultOutput(LlmContextItem item)
    {
        bool hasBinary = item.Content.Any(part => part.Entry.ContentInfo.MediaType != MediaType.Text);

        if (!hasBinary)
        {
            StringBuilder text = new();
            foreach (InferenceContentPart part in item.Content)
                if (part.Entry.Text is { } partText)
                    text.Append(partText);

            return JsonValue.Create(text.ToString())!;
        }

        JsonArray parts = new();
        foreach (InferenceContentPart part in item.Content)
            parts.Add(SerializeInputPart(part, outputText: false));

        return parts;
    }

    /// <summary>Reads a string value from an item's properties bag, tolerating JsonElement values.</summary>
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

    /// <summary>Serializes one tool definition as a flat function tool.</summary>
    /// <remarks>
    /// The explicit <c>strict: false</c> opts out of the Responses API default, which attempts to normalize the
    /// schema into strict mode and forces every property into <c>required</c>. Strict normalization would
    /// corrupt the meaning of optional parameters.
    /// </remarks>
    private static JsonNode SerializeTool(ToolDescriptor tool)
    {
        JsonObject function = new()
        {
            ["type"] = "function",
            ["name"] = tool.ToolName,
            ["description"] = tool.Description,
            ["strict"] = false,
        };

        if (tool.Parameters is { Count: > 0 })
            function["parameters"] = SerializeParameterSchema(tool.Parameters);

        return function;
    }

    /// <summary>Serializes the declared parameters as the JSON schema object the provider expects.</summary>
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

    /// <summary>Reads the provider's usage object into the canonical shape.</summary>
    private static InferenceUsage ReadUsage(JsonElement usage)
    {
        int inputTokens = usage.TryGetProperty("input_tokens", out JsonElement inputTokensElement) && inputTokensElement.ValueKind == JsonValueKind.Number
            ? inputTokensElement.GetInt32() : 0;
        int outputTokens = usage.TryGetProperty("output_tokens", out JsonElement outputTokensElement) && outputTokensElement.ValueKind == JsonValueKind.Number
            ? outputTokensElement.GetInt32() : 0;
        int totalTokens = usage.TryGetProperty("total_tokens", out JsonElement totalTokensElement) && totalTokensElement.ValueKind == JsonValueKind.Number
            ? totalTokensElement.GetInt32() : inputTokens + outputTokens;

        int? cachedInputTokens = null;
        if (usage.TryGetProperty("input_tokens_details", out JsonElement inputDetails)
            && inputDetails.TryGetProperty("cached_tokens", out JsonElement cachedTokens)
            && cachedTokens.ValueKind == JsonValueKind.Number)
        {
            cachedInputTokens = cachedTokens.GetInt32();
        }

        int? reasoningTokens = null;
        if (usage.TryGetProperty("output_tokens_details", out JsonElement outputDetails)
            && outputDetails.TryGetProperty("reasoning_tokens", out JsonElement reasoningTokensElement)
            && reasoningTokensElement.ValueKind == JsonValueKind.Number)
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

    /// <summary>Reads the provider's error object, when present, into a message.</summary>
    private static string ReadProviderError(JsonElement response)
    {
        if (!response.TryGetProperty("error", out JsonElement error) || error.ValueKind != JsonValueKind.Object)
            return "no error detail supplied";

        string code = error.TryGetProperty("code", out JsonElement codeElement) && codeElement.ValueKind == JsonValueKind.String
            ? codeElement.GetString() ?? "unknown"
            : "unknown";
        string message = error.TryGetProperty("message", out JsonElement messageElement) && messageElement.ValueKind == JsonValueKind.String
            ? messageElement.GetString() ?? string.Empty
            : string.Empty;

        return $"{code}: {message}";
    }

    /// <summary>Reads the joined summary text from a completed reasoning output item.</summary>
    /// <param name="reasoningItem">The <c>item</c> payload of a <c>response.output_item.done</c> event whose type is <c>reasoning</c>.</param>
    /// <param name="summary">The concatenated summary text when at least one summary part carries text.</param>
    /// <returns>Whether any non-empty summary text was found.</returns>
    private static bool TryReadReasoningSummary(JsonElement reasoningItem, out string? summary)
    {
        summary = null;
        if (!reasoningItem.TryGetProperty("summary", out JsonElement summaryArray)
            || summaryArray.ValueKind != JsonValueKind.Array)
            return false;

        StringBuilder text = new();
        foreach (JsonElement part in summaryArray.EnumerateArray())
        {
            if (part.ValueKind == JsonValueKind.Object
                && part.TryGetProperty("text", out JsonElement textElement)
                && textElement.ValueKind == JsonValueKind.String)
                text.Append(textElement.GetString());
        }

        if (text.Length == 0)
            return false;

        summary = text.ToString();
        return true;
    }

    /// <summary>Reads a string-valued property from a JSON object.</summary>
    private static bool TryReadText(JsonElement element, string propertyName, out string value)
    {
        if (element.TryGetProperty(propertyName, out JsonElement property) && property.ValueKind == JsonValueKind.String)
        {
            value = property.GetString() ?? string.Empty;
            return true;
        }

        value = string.Empty;
        return false;
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Reads server-sent events until a terminal event. <c>response.output_text.delta</c> and
    /// <c>response.reasoning_summary_text.delta</c> / <c>response.reasoning_text.delta</c> feed the text
    /// channels; reasoning encrypted blobs arrive on <c>response.output_item.done</c> and are emitted as
    /// reasoning parts marked with <see cref="EncryptedReasoning.FileFormat"/>. Tool call arguments stream as
    /// <c>response.function_call_arguments.delta</c> and settle at <c>response.output_item.done</c>.
    /// <c>response.failed</c>, <c>response.incomplete</c> (SIWC profile), an <c>error</c> event, and a stream
    /// that ends without a terminal event all throw. Under the standard profile, <c>response.incomplete</c>
    /// returns the partial result with the provider's reason as the finish reason.
    /// </remarks>
    /// <exception cref="JsonException">A data line is not valid JSON.</exception>
    /// <exception cref="OperationCanceledException">The read is cancelled.</exception>
    /// <exception cref="InvalidOperationException">The provider reported a failed or incomplete response, or the stream ended without a terminal event.</exception>
    public async Task<InferenceResult> ParseStreamingResponseAsync(
        StreamReader reader,
        IContentStream? contentStream,
        CancellationToken cancellationToken)
    {
        StreamPartAccumulator parts = new();
        Dictionary<int, PendingToolCall> pendingCalls = [];
        string? finishReason = null;
        InferenceUsage? usage = null;
        bool terminalSeen = false;
        long reasoningCharsStreamed = 0;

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

            using JsonDocument document = JsonDocument.Parse(data);
            JsonElement root = document.RootElement;

            if (!root.TryGetProperty("type", out JsonElement typeElement) || typeElement.ValueKind != JsonValueKind.String)
                continue;

            string eventType = typeElement.GetString()!;

            switch (eventType)
            {
                case "response.output_text.delta":
                    if (TryReadText(root, "delta", out string textToken))
                    {
                        parts.AppendText(InferencePartKind.Content, textToken);
                        contentStream?.GetChannel("response").WriteToken(textToken);
                    }
                    break;

                case "response.reasoning_summary_text.delta":
                case "response.reasoning_text.delta":
                    if (TryReadText(root, "delta", out string reasoningToken))
                    {
                        reasoningCharsStreamed += reasoningToken.Length;
                        parts.AppendText(InferencePartKind.Reasoning, reasoningToken);
                        contentStream?.GetChannel("thinking").WriteToken(reasoningToken);
                    }
                    break;

                case "response.output_item.added":
                    if (TryGetFunctionCallItem(root, out string? addedItemType, out int addedIndex, out _, out _, out _) && addedItemType == "function_call")
                    {
                        pendingCalls.TryAdd(addedIndex, new PendingToolCall());
                    }
                    break;

                case "response.function_call_arguments.delta":
                    if (root.TryGetProperty("output_index", out JsonElement deltaIndex) && deltaIndex.TryGetInt32(out int deltaOutputIndex))
                    {
                        if (!pendingCalls.TryGetValue(deltaOutputIndex, out PendingToolCall? pending))
                        {
                            pending = new PendingToolCall();
                            pendingCalls[deltaOutputIndex] = pending;
                        }
                        if (TryReadText(root, "delta", out string argsDelta))
                            pending.Arguments.Append(argsDelta);
                    }
                    break;

                case "response.function_call_arguments.done":
                    if (root.TryGetProperty("output_index", out JsonElement doneIndex) && doneIndex.TryGetInt32(out int doneOutputIndex))
                    {
                        if (!pendingCalls.TryGetValue(doneOutputIndex, out PendingToolCall? pending))
                        {
                            pending = new PendingToolCall();
                            pendingCalls[doneOutputIndex] = pending;
                        }
                        if (TryReadText(root, "arguments", out string finalArguments))
                        {
                            pending.Arguments.Clear();
                            pending.Arguments.Append(finalArguments);
                        }
                    }
                    break;

                case "response.output_item.done":
                    if (TryGetFunctionCallItem(root, out string? doneItemType, out int doneItemIndex, out JsonElement callId, out JsonElement name, out JsonElement arguments))
                    {
                        if (doneItemType == "function_call")
                        {
                            string callIdValue = callId.ValueKind == JsonValueKind.String ? callId.GetString()! : $"call_{Guid.NewGuid():N}";
                            string nameValue = name.ValueKind == JsonValueKind.String ? name.GetString() ?? string.Empty : string.Empty;
                            string argsValue = arguments.ValueKind == JsonValueKind.String ? arguments.GetString() ?? "" : "{}";

                            pendingCalls.Remove(doneItemIndex);

                            if (string.IsNullOrEmpty(nameValue))
                            {
                                _logger.LogWarning("Dropping a completed function_call item with no name at output index {OutputIndex}", doneItemIndex);
                            }
                            else
                            {
                                parts.AppendPart(new ToolCall
                                {
                                    Kind = InferencePartKind.ToolCall,
                                    Id = callIdValue,
                                    Name = nameValue,
                                    Arguments = argsValue.Length > 0 ? argsValue : null,
                                });
                            }
                        }
                        else if (doneItemType == "reasoning" && root.TryGetProperty("item", out JsonElement reasoningItem))
                        {
                            // Providers do not always stream summary deltas; some carry the summary only on the
                            // completed reasoning item. Recover it there, but only when nothing streamed, so
                            // the summary is not duplicated.
                            if (reasoningCharsStreamed == 0 && TryReadReasoningSummary(reasoningItem, out string? summaryText) && summaryText is not null)
                            {
                                parts.AppendText(InferencePartKind.Reasoning, summaryText);
                                contentStream?.GetChannel("thinking").WriteToken(summaryText);
                            }

                            if (reasoningItem.TryGetProperty("encrypted_content", out JsonElement encrypted)
                                && encrypted.ValueKind == JsonValueKind.String && encrypted.GetString() is { Length: > 0 } blob)
                            {
                                ContentEntry entry = ContentEntry.FromText(blob);
                                entry = entry with { ContentInfo = entry.ContentInfo with { FileFormat = EncryptedReasoning.FileFormat } };
                                parts.AppendPart(new InferenceContentPart { Kind = InferencePartKind.Reasoning, Entry = entry });
                            }
                            else if (reasoningCharsStreamed == 0)
                            {
                                _logger.LogWarning("The provider returned a reasoning item with no streamed summary and no summary text on the completed item.");
                            }
                        }
                    }
                    break;

                case "response.completed":
                    if (root.TryGetProperty("response", out JsonElement completed))
                    {
                        if (completed.TryGetProperty("usage", out JsonElement completedUsage))
                            usage = ReadUsage(completedUsage);
                        finishReason = "stop";
                    }
                    terminalSeen = true;
                    break;

                case "response.incomplete":
                    if (root.TryGetProperty("response", out JsonElement incomplete))
                    {
                        if (incomplete.TryGetProperty("usage", out JsonElement incompleteUsage))
                            usage = ReadUsage(incompleteUsage);

                        string reason = "incomplete";
                        if (incomplete.TryGetProperty("incomplete_details", out JsonElement details)
                            && details.TryGetProperty("reason", out JsonElement reasonElement)
                            && reasonElement.ValueKind == JsonValueKind.String)
                            reason = reasonElement.GetString() ?? "incomplete";

                        if (_profile == ResponsesApiProfile.Siwc)
                            throw new InvalidOperationException($"The provider reported an incomplete response: {reason}.");

                        finishReason = reason;
                    }
                    terminalSeen = true;
                    break;

                case "response.failed":
                    string failure = root.TryGetProperty("response", out JsonElement failed)
                        ? ReadProviderError(failed)
                        : "unknown provider failure";
                    throw new InvalidOperationException($"The provider reported a failed response: {failure}.");

                case "error":
                    string code = TryReadText(root, "code", out string errorCode) ? errorCode : "unknown";
                    string message = TryReadText(root, "message", out string errorMessage) ? errorMessage : "no message supplied";
                    throw new InvalidOperationException($"The provider stream reported an error: {code}: {message}.");
            }
        }

        if (!terminalSeen)
            throw new InvalidOperationException("The provider's stream ended without a terminal event.");

        return new InferenceResult
        {
            Parts = parts.Complete(),
            FinishReason = finishReason,
            Usage = usage
        };
    }

    /// <summary>Reads the output item carried by an item event, when it is a function_call or reasoning item.</summary>
    private static bool TryGetFunctionCallItem(
        JsonElement root,
        out string? itemType,
        out int outputIndex,
        out JsonElement value1,
        out JsonElement value2,
        out JsonElement value3)
    {
        itemType = null;
        outputIndex = -1;
        value1 = default;
        value2 = default;
        value3 = default;

        if (!root.TryGetProperty("item", out JsonElement item) || item.ValueKind != JsonValueKind.Object)
            return false;

        if (!item.TryGetProperty("type", out JsonElement typeElement) || typeElement.ValueKind != JsonValueKind.String)
            return false;

        itemType = typeElement.GetString();

        if (root.TryGetProperty("output_index", out JsonElement indexElement) && indexElement.TryGetInt32(out int parsed))
            outputIndex = parsed;

        if (itemType == "function_call")
        {
            item.TryGetProperty("call_id", out value1);
            item.TryGetProperty("name", out value2);
            item.TryGetProperty("arguments", out value3);
            return true;
        }

        return itemType == "reasoning";
    }

    /// <summary>One tool call being assembled from its stream events.</summary>
    private sealed class PendingToolCall
    {
        /// <summary>The arguments JSON, accumulated across deltas.</summary>
        public StringBuilder Arguments { get; } = new();
    }
}
