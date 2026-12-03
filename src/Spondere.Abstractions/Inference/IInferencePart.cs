using System.Text.Json.Serialization;
using Spondere.Abstractions.Content;

namespace Spondere.Abstractions.Inference;

/// <summary>One part of an inference result.</summary>
/// <remarks>
/// The discriminator names the concrete type.
/// A result crosses the server boundary as JSON,
/// and the serializer needs the discriminator to rebuild each part from an interface list.
/// </remarks>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "part_type")]
[JsonDerivedType(typeof(InferenceContentPart), "content_part")]
[JsonDerivedType(typeof(ToolCall), "tool_call")]
public interface IInferencePart
{
    /// <summary>The Inference Part Kind</summary>
    /// <value>content, reasoning, tool call</value>
    public InferencePartKind  Kind { get; init; }
}

public enum InferencePartKind
{
    Content,
    Reasoning,
    ToolCall
}
