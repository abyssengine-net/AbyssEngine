# ClipEvent

Record in `Abyss.Core`, from `Abyss.Core`.

One event on a clip, as its model's import settings wrote it.

```csharp
public record ClipEvent
```

## Constructors

### ClipEvent

```csharp
public ClipEvent(float Time, string Type, string Fields)
```

One event on a clip, as its model's import settings wrote it.

**Parameters**

- `Time`: When, in seconds from the clip's start.
- `Type`: The name its struct is registered by: `Footstep`.
- `Fields`: Its fields, a JSON object, by their names, as a scene keeps a component's.

## Properties

### Time

```csharp
public float Time { get; init; }
```

When, in seconds from the clip's start.

### Type

```csharp
public string Type { get; init; }
```

The name its struct is registered by: `Footstep`.

### Fields

```csharp
public string Fields { get; init; }
```

Its fields, a JSON object, by their names, as a scene keeps a component's.
