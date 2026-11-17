# SceneLoad

Record in `Abyss.Core.Scenes`, from `Abyss.Core`.

What came of building a scene in a world.

```csharp
public record SceneLoad
```

## Constructors

### SceneLoad

```csharp
public SceneLoad(SceneId Scene, IReadOnlyList<ulong> Entities, IReadOnlyDictionary<string, ulong> Named, IReadOnlyList<string> Notes)
```

What came of building a scene in a world.

**Parameters**

- `Scene`: The scene every entity was put in, by which it is found, saved or unloaded later.
- `Entities`: The entities that were spawned, in the document's order.
- `Named`: The entities the document named, by that name, for a caller to find one.
- `Notes`: What the load could not honor: a component this world does not have, a mesh nobody supplied, a field that has changed shape. Repeats are collapsed.

## Properties

### Scene

```csharp
public SceneId Scene { get; init; }
```

The scene every entity was put in, by which it is found, saved or unloaded later.

### Entities

```csharp
public IReadOnlyList<ulong> Entities { get; init; }
```

The entities that were spawned, in the document's order.

### Named

```csharp
public IReadOnlyDictionary<string, ulong> Named { get; init; }
```

The entities the document named, by that name, for a caller to find one.

### Notes

```csharp
public IReadOnlyList<string> Notes { get; init; }
```

What the load could not honor: a component this world does not have, a mesh nobody supplied, a field that has changed shape. Repeats are collapsed.
