# DataAssetAttribute

Class in `Abyss.Core`, from `Abyss.Core`.

Marks a struct as a kind of data asset, declared in a game's or a package's code: files of it, `name.asset`, made from the Project panel's Create menu under [`DataAssetAttribute.Menu`](abyss.core.dataassetattribute.md#menu), edited in the Inspector with its fields' rows, named by an [`AssetRef<T>`](abyss.core.assetref-1.md) field of a component, of settings or of another data asset, packed with the game and read with [`World.Data`](abyss.core.world.md#datat).

```csharp
public sealed class DataAssetAttribute : Attribute
```

## Remarks

**Plain values**, as a component's are - numbers, enums, fixed lists, fixed text, masks of the layers, and references to other assets - what its fields' initializers say where a file says nothing of a field; a field renamed is found by [`FormerlySerializedAsAttribute`](abyss.core.formerlyserializedasattribute.md).

## Constructors

### DataAssetAttribute

```csharp
public DataAssetAttribute(string title)
```

A kind of data asset called `title`, what Create offers and the Inspector heads it with.

**Parameters**

- `title`: Its name: `Physics Material 2D`.

## Properties

### Title

```csharp
public string Title { get; }
```

Its name, which Create offers and the Inspector heads one with.

### Menu

```csharp
public string? Menu { get; init; }
```

Where Create offers it, its parts joined by `/` - `Physics 2D` - or nothing for Create itself.
