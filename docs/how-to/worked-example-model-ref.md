# Type example: ModelRef

`ModelRef` is the fullest pool type in the tree. It carries no functional
data of its own in a profile, resolves through two pools, and fails with a
message that names the fix. This page reads it end to end. The other types
are shorter instances of the same shape; they are listed at the end.

A model names a *provider*, not an endpoint: the provider carries the base URL
and anchors the credential, the endpoint names the adapter, and the endpoint
is bound per graph on the request builder's `endpoint` input - not by the
model.

## The record

`src/Spondere.Abstractions/Types/Resources/ModelRef.cs`:

```csharp
public sealed record ModelRef : IGraphType, IPoolReference
{
    public required string PoolEntryId { get; init; }

    public string ProviderModelId { get; init; } = "";

    public ProviderRef? Provider { get; init; }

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
- `Provider` - the resolved provider, filled by resolution. Null in a
  profile.

`DisplayName = "Models"` is what a surface shows for the type. It is not a
key and never appears on the wire.

`SupportsEmbedded = false`: a model is always a pool reference. There is
no inline shape for "which model" that makes sense in a profile.

## The entry fields

`src/Spondere.Inference/ModelPoolTypeDefinition.cs`:

```csharp
private const string ProviderModelIdKey = "provider_model_id";
private const string ProviderRefKey = "provider_ref";

private static readonly PoolEntryField ProviderModelIdField = new()
{
    Key = ProviderModelIdKey,
    Label = "Provider model id",
    Tooltip = "The exact model name the inference provider endpoint expects.",
    Placeholder = "llama3:latest"
};

private static readonly PoolEntryField ProviderRefField = new()
{
    Key = ProviderRefKey,
    Label = "Provider",
    Tooltip = "Where this model is served. Only providers in the same pool scope are offered.",
    Required = true,
    Widget = Widget.PoolEntry,
    TargetTypeName = nameof(ProviderRef)
};

public override IReadOnlyList<PoolEntryField> PoolEntryFields =>
    [PoolEntryField.DisplayName, ProviderModelIdField, ProviderRefField];

public override string EntryIdPlaceholder => "llm-model";
```

Three fields, in display order: the friendly label, the provider binding,
the provider picker. `TargetTypeName = nameof(ProviderRef)` is what turns
the provider field into a picker over provider entries; without it the
editor would render a text box.

The keys are constants because `ResolveAsync` reads the same keys. One
declaration, two readers, no drift. They are `private const` - an
implementation detail of the definition, not part of its surface.

## Resolution

The base class handles qualification, scope, and membership. What is left
is the part specific to a model: read the entry, resolve the provider it
names, attach both.

```csharp
protected override async Task<PoolValidationResult> ResolveAsync(
    ModelRef reference,
    PoolEntry entry,
    PoolResolutionContext context,
    CancellationToken cancellationToken)
{
    cancellationToken.ThrowIfCancellationRequested();

    string? providerReferenceId = entry.Properties?.GetValueOrDefault(ProviderRefKey);

    if (string.IsNullOrWhiteSpace(providerReferenceId))
    {
        return PoolValidationResult.Invalid(
            $"Model entry '{entry.Id}' names no provider. Choose one in the model's settings.");
    }

    IReadOnlyList<PoolEntry> providerEntries = await context.GetEntriesAsync(
        nameof(ProviderRef), context.Scope, cancellationToken);

    PoolResolutionContext providerContext = new(
        nameof(ProviderRef), context.Scope, providerEntries, context.GetEntriesAsync);

    ProviderPoolTypeDefinition providerDefinition = new();
    ProviderRef providerReference = new() { PoolEntryId = providerReferenceId };

    PoolValidationResult providerResult = await providerDefinition.ValidateAsync(
        providerReference, providerContext, cancellationToken);

    if (!providerResult.IsValid)
    {
        return PoolValidationResult.Invalid(
            $"Model entry '{entry.Id}' names provider '{providerReferenceId}', which does not resolve: {providerResult.Error}");
    }

    ModelRef resolved = reference with
    {
        ProviderModelId = entry.Properties?.GetValueOrDefault(ProviderModelIdKey) ?? entry.Id,
        Provider = (ProviderRef)providerResult.ResolvedValue!
    };

    return PoolValidationResult.Valid(resolved);
}
```

Three things to notice.

**The provider is resolved through its own definition.** The model does not
re-check qualification, scope, or membership - `ProviderPoolTypeDefinition`
does, against a child context built for `ProviderRef`. The scope check
therefore applies to the provider lookup too, which is why a model entry
cannot name a provider in the other scope.

**A missing or broken provider fails the model.** There is no partial
resolution: a `ModelRef` with a provider model id and no provider is not a
dispatch target, so the result is invalid with a message that names the
provider and carries its error.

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
`Spondere.Client/PoolTypes`, because it depends on `ProviderPoolTypeDefinition`,
which owns the provider's base-URL normalization. The registration site does
not care where the class lives; it cares that both calls happen.

## What the resolved value looks like

A profile carries:

```json
{ "pool_entry_id": "server/llama-70b" }
```

After resolution the node receives a `ModelRef` with `PoolEntryId` as
written, `ProviderModelId` from the entry, and a `Provider` whose
`BaseUrl` and `Scope` came from the provider entry. The endpoint - which
adapter serializes the dispatch - is bound separately: it is a
config-surfaced input on the request builder (`endpoint`), resolved from
the endpoint pool the same way. The dispatcher reads the adapter key from
the request's `Endpoint`, the credential from the secret store keyed by
the provider entry's id, and the base URL from the provider. The
credential is never part of any entry.

## The shorter examples

| Type | What it shows |
| --- | --- |
| `TriggerRef` | A pool type with no data. No fields beyond `DisplayName`, base `ResolveAsync` unchanged. |
| `StringValue` | A pool type that is also embeddable. Resolution copies `text` onto the reference. |
| `SystemPrompt` | The same shape with an `MdBox` field, and a `PoolEntryId` that is not `required` because the embedded path leaves it empty. |
| `ProviderRef` | An entry-normalization hook (`NormalizeEntry`) applied at write time, not resolution time. |
| `EndpointRef` | The adapter-only counterpart: an entry declaring `adapter_key`, resolved to the key and the scope and nothing else. |

`ProviderRef` is the one to read if you need to reject or rewrite an entry
as it is written rather than as it is read.
