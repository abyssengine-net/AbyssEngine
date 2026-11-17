# SceneImageWritten

Record in `Abyss.Core.Scenes`, from `Abyss.Core`.

What writing a scene's image did.

```csharp
public record SceneImageWritten
```

## Constructors

### SceneImageWritten

```csharp
public SceneImageWritten(int Entities, IReadOnlyList<string> Notes)
```

What writing a scene's image did.

**Parameters**

- `Entities`: How many entities it holds, its prefab instances built.
- `Notes`: What could not be written exactly, in words, as a load of the file would say it.

## Properties

### Entities

```csharp
public int Entities { get; init; }
```

How many entities it holds, its prefab instances built.

### Notes

```csharp
public IReadOnlyList<string> Notes { get; init; }
```

What could not be written exactly, in words, as a load of the file would say it.
