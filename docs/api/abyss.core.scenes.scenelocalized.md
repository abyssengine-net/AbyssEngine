# SceneLocalized

Record in `Abyss.Core.Scenes`, from `Abyss.Core`.

The string of the game's a field names: its table and its entry, and what it is called.

```csharp
public record SceneLocalized
```

## Constructors

### SceneLocalized

```csharp
public SceneLocalized(AssetGuid Table, uint Entry, string? Name)
```

The string of the game's a field names: its table and its entry, and what it is called.

**Parameters**

- `Table`: Its string table's identity; [`AssetGuid.None`](abyss.core.assetguid.md#none) for no string.
- `Entry`: Its entry's identity in the table.
- `Name`: Its name, `Menu.Play`, as it was when the file was written; null where nothing said.

## Properties

### Table

```csharp
public AssetGuid Table { get; init; }
```

Its string table's identity; [`AssetGuid.None`](abyss.core.assetguid.md#none) for no string.

### Entry

```csharp
public uint Entry { get; init; }
```

Its entry's identity in the table.

### Name

```csharp
public string? Name { get; init; }
```

Its name, `Menu.Play`, as it was when the file was written; null where nothing said.
