# ClipMarker

Record struct in `Abyss.Core`, from `Abyss.Core`.

One sync marker on a clip: a moment named for what happens there — `LeftDown`, where the left foot lands. A clip faded into starts at the moment of the clip it fades from that their markers say is the same, so a walk fading into a run keeps its feet in step.

```csharp
public readonly record struct ClipMarker
```

## Remarks

Between the marker the clip faded from passed last and its next, the clip faded into starts the same fraction of the way between its markers of those names; a cut, a fade of no time, starts at the beginning.

## Constructors

### ClipMarker

```csharp
public ClipMarker(float Time, string Name)
```

One sync marker on a clip: a moment named for what happens there — `LeftDown`, where the left foot lands. A clip faded into starts at the moment of the clip it fades from that their markers say is the same, so a walk fading into a run keeps its feet in step.

**Parameters**

- `Time`: When, in seconds from the clip's start.
- `Name`: What it is called; markers of one name on two clips are the same moment.

Between the marker the clip faded from passed last and its next, the clip faded into starts the same fraction of the way between its markers of those names; a cut, a fade of no time, starts at the beginning.

## Properties

### Time

```csharp
public float Time { get; init; }
```

When, in seconds from the clip's start.

### Name

```csharp
public string Name { get; init; }
```

What it is called; markers of one name on two clips are the same moment.
