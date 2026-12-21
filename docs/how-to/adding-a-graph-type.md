# Adding a graph type

A graph type is the unit the engine moves between ports, stores in a
profile, and renders in a surface. This page covers a plain type: one that
carries its value inline. If the value should come from a pool, read this
page first, then [Adding a pool type](adding-a-pool-type).

## The contract

`IGraphType` has one member:

```csharp
public interface IGraphType
{
    static abstract GraphTypeDefinition GraphTypeDefinition { get; }
}
```

A type is a `sealed record` that implements it. The record carries the
value; the static property carries the metadata. The engine never sees the
record's members directly - it reads the metadata.

```csharp
public sealed record IntValue : IGraphType
{
    public int Value { get; init; }

    public static GraphTypeDefinition GraphTypeDefinition =>
        new()
        {
            ClrType = typeof(IntValue),
            SupportsPool = false,
            SupportsEmbedded = true,
            Fields =
            [
                new() { Name = nameof(Value), Widget = Widget.IntField }
            ]
        };
}
```

That is the whole shape. Everything else on this page is the detail of the
metadata.

## The metadata

`GraphTypeDefinition` carries these members:

| Member | Type | What it means |
| --- | --- | --- |
| `ClrType` | `Type` | The CLR type. The type's name - `ClrType.Name` - is its identity everywhere: the registry, the pool key, the wire value. |
| `SupportsPool` | `bool` | The value resolves from a pool. Requires `IPoolReference` on the record and a registered pool definition. |
| `SupportsEmbedded` | `bool` | A profile may carry the value directly. |
| `IsGraphOnly` | `bool` | The value belongs to the graph alone. Never reaches a profile. See below. |
| `DisplayName` | `string?` | The label human-facing surfaces show. Null means the type name. Never a key, never a wire value. |
| `Fields` | `IReadOnlyList<EmbeddedField>` | The members of the embedded value, in display order. |

`TypeName` is derived from `ClrType`. You do not declare it, and you cannot
set it. Two types with the same CLR type name collide; the registry rejects
the second one at startup.

`IsSurfaced` and `IsAuthorSurfaced` (both `bool`) are derived from the flags above. You
do not set them. `IsSurfaced` is true when the type supports a pool or an
embedded value; `IsAuthorSurfaced` is true for a type that carries an
embedded value and is not graph-only - that is the case where the graph
author decides whether the input appears in a profile. A pool-only type
always surfaces; a pool-and-embedded type is the author's choice, and an
unsurfaced one resolves from the graph value as a fixed value.

### Choosing the flags

- **Embedded only** (`SupportsEmbedded = true`): the profile carries the
  value.
- **Pool only** (`SupportsPool = true`): the profile carries a reference;
  the pool carries the value.
- **Both** (`SupportsPool = true`, `SupportsEmbedded = true`): the profile
  entry's config source selects which.
- **Neither** (both false): a runtime payload. It travels on ports and is
  never stored in a profile.
- **Graph-only** (`IsGraphOnly = true`): set on the graph, never in a
  profile. A graph-only type still carries an embedded value, because the
  graph author enters it in the node inspector; what it does not carry is a
  surfacing choice.

`SupportsPool = true` without `IPoolReference` on the record is invalid.
The pool machinery reads the reference through that interface; a pool type
that does not implement it fails at resolution time, not at registration.

## Fields

`Fields` is the embedded value's whole contract. A surface renders one
control per entry, and the serializer derives the stored key from the
member name. There is no second declaration of the shape anywhere else, so
the list cannot disagree with the record.

```csharp
Fields =
[
    new() { Name = nameof(Value), Widget = Widget.IntField }
]
```

`EmbeddedField` carries:

| Member | Type | What it means |
| --- | --- | --- |
| `Name` | `string` (required) | The member name on the record, exactly as declared. `nameof` keeps it honest. |
| `Widget` | `Widget` (required) | How the member is entered. See `Widget`. |
| `Optional` | `bool` | The member may be left unset. An unset member is absent from the stored value. |
| `SelectOptions` | `IReadOnlyList<string>?` | The values a `Widget.Select` member offers, in display order. |

Rules the registry enforces at startup:

- A type with `SupportsEmbedded = true` must declare at least one field.
  Registration throws otherwise. The error names the type.
- A type with no embedded value declares none.

A member is always a scalar. A value that needs its own compound shape
declares its own type and carries it on a port.

`Widget` is a closed enum: `TextField`, `TextBox`, `MdBox`, `CheckBox`,
`IntField`, `FloatField`, `PoolEntry`, `AdapterKey`, `VariableName`,
`Select`, `FilePath`. The engine ignores the axis; surfaces read it.

## Registration

Types are registered at the composition root, in
`src/Spondere.Client/ClientServiceCollectionExtensions.cs`, inside the
`GraphTypeRegistry` singleton:

```csharp
graphTypeRegistry.Register<IntValue>();
```

`Register<T>` reads `T.GraphTypeDefinition` and stores it under
`ClrType.Name`. It throws when the name is already registered, and when an
embedded type declares no fields. Both failures happen at startup, before
any surface or profile is involved.

There is no attribute, no scanning, and no manifest. A type that is not
registered does not exist as far as the engine is concerned: a port naming
it fails validation, and a profile carrying its key reports an unknown
type.

## Checklist for a new embedded type

1. Add a `sealed record` in `src/Spondere.Abstractions/Types/Resources/`.
2. Implement `IGraphType` with a `static GraphTypeDefinition` property.
3. Declare `Fields` for every embedded member, in display order.
4. Register the type in `ClientServiceCollectionExtensions.cs`.
5. If a profile should be able to carry it, confirm `SupportsEmbedded` and
   that every field has a sensible `Widget`.
6. If an instance author needs to know it exists, add it to the type catalog
   in `Docs/authoring/types.md`.

Step 6 is documentation, not code. Skip it and the type works but is
invisible to the people writing profiles by hand.

## What this page does not cover

Pool types - a type whose value comes from a shared, user-maintained list -
need the same record plus `IPoolReference` and a definition class. That is
the next page: [Adding a pool type](adding-a-pool-type).
