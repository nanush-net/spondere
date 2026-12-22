# Adding a pool type

A pool type is a graph type whose value is a reference into a named,
user-maintained list - the pool - rather than a value written into the
profile. The profile stores a qualified id; the pool stores the data; the
engine joins them at resolution time.

Read [Adding a graph type](adding-a-graph-type) first. This page assumes
the record and its `GraphTypeDefinition` already exist.

## What a pool gives you

- One list, many references. A model is defined once and named by any
  number of instances.
- A place to keep data that is not the instance author's to write - a
  provider's base URL, a model's provider model id.
- A validation step that runs before a run, so a broken reference fails at
  resolve time with a message naming the fix, not mid-run.

## The moving parts

| Piece | Role |
| --- | --- |
| The record | Carries the qualified id and, after resolution, the pool data |
| `IPoolReference` | The one member the machinery reads: `PoolEntryId` (`string`) |
| `PoolTypeDefinition<T>` | The base class that validates and resolves |
| Your definition class | Declares entry fields, and overrides what resolution needs |
| Registration | One `Register<T>` and one `RegisterValidator<T>` at the composition root |

## Step 1: the record

A pool type implements `IGraphType` and `IPoolReference`.

```csharp
public sealed record TriggerRef : IGraphType, IPoolReference
{
    public required string PoolEntryId { get; init; }

    public static GraphTypeDefinition GraphTypeDefinition =>
        new()
        {
            ClrType = typeof(TriggerRef),
            SupportsPool = true,
            SupportsEmbedded = false
        };
}
```

`PoolEntryId` is the contract. It is empty in a profile that has not picked
an entry yet, and qualified - `client/<entry-id>` or `server/<entry-id>` -
once it has. Anything else the record carries is pool-derived data: empty
in a profile, filled by resolution, read by the node at run time.

A type that supports both a pool and an embedded value declares both:
`SystemPrompt` carries `Text` (embedded) and `PoolEntryId` (the reference).
The profile entry's config source picks which path applies.

`ToString()` returning `PoolEntryId` is a convention, not a requirement.
`ModelRef`, `EndpointRef`, and `ProviderRef` do it; `SystemPrompt` does not.

## Step 2: the definition class

Extend `PoolTypeDefinition<T>`, where `T` is your record. The base class
does the work that is the same for every pool type:

- **Qualification.** The id must parse as `<scope>/<entry-id>` with a
  known scope.
- **Scope match.** The scope in the id must equal the scope being resolved.
  This is the single place a cross-scope reference is refused.
- **Membership.** The entry id must exist in the scope's pool for this
  type.
- **The error messages.** Each failure names what the user must fix.

You override three things:

```csharp
public sealed class TriggerRefPoolTypeDefinition : PoolTypeDefinition<TriggerRef>
{
    public override IReadOnlyList<PoolEntryField> PoolEntryFields =>
        [PoolEntryField.DisplayName];

    public override string EntryIdPlaceholder => "generic-trigger";
}
```

`PoolEntryFields` is the entry's whole contract. The entry editor renders
exactly these fields; the pool facade rejects an entry carrying any other
key. Include `PoolEntryField.DisplayName` when entries should carry a
friendly label. Include your own fields for the data your type reads.

`EntryIdPlaceholder` is the example id the editor shows. Make it a
plausible shape, never a real id - a plausible example gets typed
literally.

`IsDeclared(key)` on the base class reports whether a key is in your
field list. The facade uses it; you do not normally call it.

### Overriding `ResolveAsync`

The base `ResolveAsync` returns the reference unchanged. That is correct
when the entry carries no functional data - `TriggerRef` is the example.
Override it when the reference must leave resolution carrying more than the
id:

```csharp
protected override Task<PoolValidationResult> ResolveAsync(
    StringValue reference,
    PoolEntry entry,
    PoolResolutionContext context,
    CancellationToken cancellationToken)
{
    StringValue resolved = reference with
    {
        Text = entry.Properties?.GetValueOrDefault(ValueField.Key) ?? entry.Id
    };

    return Task.FromResult(PoolValidationResult.Valid(resolved));
}
```

`PoolEntry.Properties` is `IReadOnlyDictionary<string, string>?`. Every
value in a pool entry is a string. Read by key, tolerate absence, and fall
back to something readable rather than throwing - the entry was valid when
it was written, but the pool file is user-editable on disk.

Return `PoolValidationResult.Invalid(...)` when the entry is present but
unusable - a missing required property, a value that does not parse. The
message names what the user must fix. Return `Valid(resolved)` otherwise.
Never return null.

### Cross-type resolution

An entry may name an entry in another pool. `ModelRef` is the case in this
codebase: a model entry names a provider entry, and resolving the model
means resolving that provider too.

The context carries a lookup for this:

```csharp
IReadOnlyList<PoolEntry> providerEntries = await context.GetEntriesAsync(
    nameof(ProviderRef), context.Scope, cancellationToken);

PoolResolutionContext providerContext = new(
    nameof(ProviderRef), context.Scope, providerEntries, context.GetEntriesAsync);

PoolValidationResult providerResult = await new ProviderPoolTypeDefinition()
    .ValidateAsync(providerReference, providerContext, cancellationToken);
```

Note the shape: build a child context for the target type, then run that
type's own definition against it. Do not re-implement the qualification,
scope, or membership checks - the target type's `ValidateAsync` does them,
including the scope check. Pass the same `CancellationToken`. If the child
resolution fails, fail the parent with a message that names the entry and
carries the child's error.

## Step 3: register it

In `ClientServiceCollectionExtensions.cs`, next to the other registrations:

```csharp
graphTypeRegistry.Register<TriggerRef>();
...
graphTypeRegistry.RegisterValidator<TriggerRef>(new TriggerRefPoolTypeDefinition());
```

Two calls, both required. `Register<T>` makes the type known to the
registry; `RegisterValidator<T>` attaches the pool definition. A pool type
registered without a validator resolves its definition as null and fails
config resolution. A validator registered without the type is dead code.
Both throw on duplicates at startup.

## How resolution runs, end to end

When a profile is resolved, the config layer reaches a pool-typed input and
calls the registered validator. `ValidateAsync` runs the three checks in
order, then calls your `ResolveAsync`. The result is either a valid result
carrying the filled reference, or an invalid result carrying a message.

The message is what the user sees. Write it for the person holding the
profile, not for the person reading the stack trace. Say which entry, what
is wrong with it, and what to do.

## The entry side

The entry editor renders from `PoolEntryFields` and nothing else. It does
not know your type. A field with `Widget = Widget.PoolEntry` renders a
picker over another pool type's entries, named by `TargetTypeName` - that
is how a model entry's provider field offers providers without any
per-type UI code. `Widget.AdapterKey` offers the registered adapter keys.
`Widget.Select` offers the field's `SelectOptions`.

A pool file is user-editable. Entry ids must be usable as a file name and
as a token inside a qualified reference; `PoolReferenceId.IsValidEntryId`
is the rule, and ids are rejected rather than rewritten. Entries are never
silently renamed, because a profile bound to an id would break silently.

Pool data is not secret storage. The provider credential lives outside the
pool, keyed by the provider entry's id, so a pool file can be shared without
leaking it.
Do not put secrets in an entry field.

## Checklist for a new pool type

1. Record implements `IGraphType` and `IPoolReference`; `PoolEntryId` is
   `required` or defaults to empty, never null.
2. `SupportsPool = true`. `SupportsEmbedded = true` only if a profile may
   carry the value directly.
3. Definition class extends `PoolTypeDefinition<T>`.
4. `PoolEntryFields` lists every property the type reads, in display order,
   with `DisplayName` first if entries should have labels.
5. `EntryIdPlaceholder` is a plausible shape, not a real id.
6. `ResolveAsync` overridden only if the reference leaves resolution
   carrying more than the id.
7. Cross-type lookups go through `context.GetEntriesAsync` and the target
   type's own definition.
8. Registered twice in the composition root: `Register<T>` and
   `RegisterValidator<T>`.
9. Error messages name the entry and the fix.
