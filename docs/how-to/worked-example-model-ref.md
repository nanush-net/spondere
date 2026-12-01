# Type example: ModelRef

`ModelRef` is the fullest pool type in the tree. It carries no functional
data of its own in a profile, resolves through two pools, and fails with a
message that names the fix. This page reads it end to end. The other types
are shorter instances of the same shape; they are listed at the end.

## The record

`src/Spondere.Abstractions/Types/Resources/ModelRef.cs`:

```csharp
public sealed record ModelRef : IGraphType, IPoolReference
{
    public required string PoolEntryId { get; init; }

    public string ProviderModelId { get; init; } = "";

    public EndpointRef? Endpoint { get; init; }

    public static GraphTypeDefinition GraphTypeDefinition =>
        new()
        {
            ClrType = typeof(ModelRef),
            DisplayName = "Models",
            SupportsPool = true,
            SupportsEmbedded = false
        };

    public override string ToString() => PoolEntryId;
}
```

Three members, three roles:

- `PoolEntryId` - what a profile stores. Required, because a `ModelRef`
  without an entry is meaningless.
- `ProviderModelId` - the provider's name for the model, filled by
  resolution. Empty in a profile.
- `Endpoint` - the resolved endpoint, filled by resolution. Null in a
  profile.

`DisplayName = "Models"` is what a surface shows for the type. It is not a
key and never appears on the wire.

`SupportsEmbedded = false`: a model is always a pool reference. There is
no inline shape for "which model" that makes sense in a profile.

## The entry fields

`src/Spondere.Inference/ModelPoolTypeDefinition.cs`:

```csharp
public const string ProviderModelIdKey = "provider_model_id";
public const string EndpointRefKey = "endpoint_ref";

private static readonly PoolEntryField ProviderModelIdField = new()
{
    Key = ProviderModelIdKey,
    Label = "Provider model id",
    Tooltip = "The exact model name the inference provider endpoint expects.",
    Placeholder = "llama3:latest"
};

private static readonly PoolEntryField EndpointRefField = new()
{
    Key = EndpointRefKey,
    Label = "Endpoint",
    Tooltip = "Where this model is served. Only endpoints in the same pool scope are offered.",
    Required = true,
    Widget = Widget.PoolEntry,
    TargetTypeName = nameof(EndpointRef)
};

public override IReadOnlyList<PoolEntryField> PoolEntryFields =>
    [PoolEntryField.DisplayName, ProviderModelIdField, EndpointRefField];

public override string EntryIdPlaceholder => "llm-model";
```

Three fields, in display order: the friendly label, the provider binding,
the endpoint picker. `TargetTypeName = nameof(EndpointRef)` is what turns
the endpoint field into a picker over endpoint entries; without it the
editor would render a text box.

The keys are constants because `ResolveAsync` reads the same keys. One
declaration, two readers, no drift.

## Resolution

The base class handles qualification, scope, and membership. What is left
is the part specific to a model: read the entry, resolve the endpoint it
names, attach both.

```csharp
protected override async Task<PoolValidationResult> ResolveAsync(
    ModelRef reference,
    PoolEntry entry,
    PoolResolutionContext context,
    CancellationToken cancellationToken)
{
    cancellationToken.ThrowIfCancellationRequested();

    string? endpointReferenceId = entry.Properties?.GetValueOrDefault(EndpointRefKey);

    if (string.IsNullOrWhiteSpace(endpointReferenceId))
    {
        return PoolValidationResult.Invalid(
            $"Model entry '{entry.Id}' names no endpoint. Choose one in the model's settings.");
    }

    IReadOnlyList<PoolEntry> endpointEntries = await context.GetEntriesAsync(
        nameof(EndpointRef), context.Scope, cancellationToken);

    PoolResolutionContext endpointContext = new(
        nameof(EndpointRef), context.Scope, endpointEntries, context.GetEntriesAsync);

    EndpointPoolTypeDefinition endpointDefinition = new();
    EndpointRef endpointReference = new() { PoolEntryId = endpointReferenceId };

    PoolValidationResult endpointResult = await endpointDefinition.ValidateAsync(
        endpointReference, endpointContext, cancellationToken);

    if (!endpointResult.IsValid)
    {
        return PoolValidationResult.Invalid(
            $"Model entry '{entry.Id}' names endpoint '{endpointReferenceId}', which does not resolve: {endpointResult.Error}");
    }

    ModelRef resolved = reference with
    {
        ProviderModelId = entry.Properties?.GetValueOrDefault(ProviderModelIdKey) ?? entry.Id,
        Endpoint = (EndpointRef)endpointResult.ResolvedValue!
    };

    return PoolValidationResult.Valid(resolved);
}
```

Three things to notice.

**The endpoint is resolved through its own definition.** The model does not
re-check qualification, scope, or membership - `EndpointPoolTypeDefinition`
does, against a child context built for `EndpointRef`. The scope check
therefore applies to the endpoint lookup too, which is why a model entry
cannot name an endpoint in the other scope.

**A missing or broken endpoint fails the model.** There is no partial
resolution: a `ModelRef` with a provider model id and no endpoint is not a
dispatch target, so the result is invalid with a message that names the
endpoint and carries its error.

**`ProviderModelId` falls back to the entry id.** An entry with no
`provider_model_id` still resolves, using the id as the provider's model
name. That is a deliberate default for pools where the two coincide; the
field exists for when they do not.

## Registration

```csharp
graphTypeRegistry.Register<ModelRef>();
...
graphTypeRegistry.RegisterValidator<ModelRef>(new ModelPoolTypeDefinition());
```

`ModelPoolTypeDefinition` lives in `Spondere.Inference`, not
`Spondere.Client/PoolTypes`, because it depends on `EndpointPoolTypeDefinition`,
which owns the endpoint's base-URL normalization. The registration site does
not care where the class lives; it cares that both calls happen.

## What the resolved value looks like

A profile carries:

```json
{ "pool_entry_id": "server/llama-70b" }
```

After resolution the node receives a `ModelRef` with `PoolEntryId` as
written, `ProviderModelId` from the entry, and an `Endpoint` whose
`BaseUrl`, `AdapterKey`, and `Scope` came from the endpoint entry. The
dispatcher reads those and nothing else.

## The shorter examples

| Type | What it shows |
| --- | --- |
| `TriggerRef` | A pool type with no data. No fields beyond `DisplayName`, base `ResolveAsync` unchanged. |
| `StringValue` | A pool type that is also embeddable. Resolution copies `text` onto the reference. |
| `SystemPrompt` | The same shape with an `MdBox` field, and a `PoolEntryId` that is not `required` because the embedded path leaves it empty. |
| `EndpointRef` | An entry-normalization hook (`NormalizeEntry`) applied at write time, not resolution time. |

`EndpointRef` is the one to read if you need to reject or rewrite an entry
as it is written rather than as it is read.
