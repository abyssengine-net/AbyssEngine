# DataAssetType

Record in `Abyss.Core`, from `Abyss.Core`.

A kind of data asset declared in code, described for an editor to make and show; see [`World.DataAssetTypes`](abyss.core.world.md#dataassettypes).

```csharp
public record DataAssetType
```

## Constructors

### DataAssetType

```csharp
public DataAssetType(string Title, string Menu, string Name, IReadOnlyList<ComponentField> Fields, IReadOnlyList<FieldHint> Hints, byte[] Start)
```

A kind of data asset declared in code, described for an editor to make and show; see [`World.DataAssetTypes`](abyss.core.world.md#dataassettypes).

**Parameters**

- `Title`: Its name, which Create offers and the Inspector heads one with.
- `Menu`: Where Create offers it, its parts joined by `/`; empty for Create itself.
- `Name`: The struct's full name, which a file names it by and its component is registered by.
- `Fields`: Its fields, as its layout has them.
- `Hints`: What its fields' attributes say of showing them.
- `Start`: The bytes one starts as: its fields' initializers.

## Properties

### Title

```csharp
public string Title { get; init; }
```

Its name, which Create offers and the Inspector heads one with.

### Menu

```csharp
public string Menu { get; init; }
```

Where Create offers it, its parts joined by `/`; empty for Create itself.

### Name

```csharp
public string Name { get; init; }
```

The struct's full name, which a file names it by and its component is registered by.

### Fields

```csharp
public IReadOnlyList<ComponentField> Fields { get; init; }
```

Its fields, as its layout has them.

### Hints

```csharp
public IReadOnlyList<FieldHint> Hints { get; init; }
```

What its fields' attributes say of showing them.

### Start

```csharp
public byte[] Start { get; init; }
```

The bytes one starts as: its fields' initializers.

### MenuPath

```csharp
public string MenuPath { get; }
```

Where Create offers it, its title last: `Physics 2D/Physics Material 2D`.
