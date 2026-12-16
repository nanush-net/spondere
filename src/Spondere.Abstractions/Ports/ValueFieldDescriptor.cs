namespace Spondere.Abstractions.Ports;

/// <summary>A value field in the data model, as consumed by the extractor, the validator, and the client.</summary>
/// <remarks>
/// A node produces these through a value field handle's <c>ToDescriptor</c> method. The wire type name is
/// what the config pipeline matches on. The default is a CLR object; JSON conversion happens at the
/// config-pipeline boundary, same as <c>NodeDefaults</c>.
/// </remarks>
/// <param name="Name">The value field's name.</param>
/// <param name="TypeName">The value field's wire type name.</param>
/// <param name="Default">The value field's default value. A value field always has a default; config overrides it when present.</param>
/// <param name="Tooltip">What the field carries, as the inspector shows it on hover. Empty when the field declares no hint.</param>
public sealed record ValueFieldDescriptor(
    string Name,
    string TypeName,
    object? Default,
    string Tooltip = "");
