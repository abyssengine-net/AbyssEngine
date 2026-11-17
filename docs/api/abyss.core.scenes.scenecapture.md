# SceneCapture

Record in `Abyss.Core.Scenes`, from `Abyss.Core`.

What came of writing a world down.

```csharp
public record SceneCapture
```

## Constructors

### SceneCapture

```csharp
public SceneCapture(SceneDocument Document, IReadOnlyList<string> Notes)
```

What came of writing a world down.

**Parameters**

- `Document`: The scene, ready to be written to a file.
- `Notes`: What the capture could not record, in plain words, repeats collapsed; empty is the good outcome.

## Properties

### Document

```csharp
public SceneDocument Document { get; init; }
```

The scene, ready to be written to a file.

### Notes

```csharp
public IReadOnlyList<string> Notes { get; init; }
```

What the capture could not record, in plain words, repeats collapsed; empty is the good outcome.
