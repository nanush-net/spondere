using Spondere.Abstractions.Types;

namespace Spondere.Abstractions.Inference;

// Pure context window - the conversation history (D-GE-061). Produced by the
// extractor, consumed by the request builder. Carries only runs and items: no
// system prompt, tools, or parameters (those live on LlmInferenceRequest).
public sealed record LlmContext : IGraphType
{
    public required IReadOnlyList<LlmContextRun> Runs { get; init; }

    public static TypeDefinition TypeDefinition =>
        new()
        {
            TypeName = TypeNames.LlmContext,
            ClrType = typeof(LlmContext),
            Surfacing = Surfacing.Authored,
            SupportsPool = false,
            SupportsFreeForm = false
        };
}

// One run = one turn through the graph. Carries run identity and the sequence
// where the run started; enables turn-level and item-level pruning.
public sealed record LlmContextRun
{
    public required string RunId { get; init; }

    public required int StartSeq { get; init; }

    public required IReadOnlyList<LlmContextItem> Items { get; init; }
}

// One item in the context window. Type is a conventional string ("user_input",
// "assistant_response", "thinking", "tool_call", "tool_result"); the engine
// stays semantically blind (D-GE-008), the adapter knows the types.
public sealed record LlmContextItem
{
    public required string Type { get; init; }

    public required int Seq { get; init; }

    public required IReadOnlyList<ContentPart> Content { get; init; }

    // Innermost iteration of the envelope's nested loop context, or null. The
    // envelope nests loops (IReadOnlyList<LoopContextEntry>); items flatten to a
    // single iteration. Inert for alpha - loops do not exist.
    public int? LoopIteration { get; init; }

    // Type-specific structured fields (call_id, tool_name, ...). Open bag:
    // unknown keys pass through. Hybrid model - typed core, open extension.
    public IReadOnlyDictionary<string, object?>? Properties { get; init; }
}
