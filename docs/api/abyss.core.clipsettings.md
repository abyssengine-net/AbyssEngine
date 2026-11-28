# ClipSettings

Record in `Abyss.Core`, from `Abyss.Core`.

How a model's clips are imported, beside how its meshes are: whether they are at all, which of them loop, and the events, curves and sync markers on each. A setting of each clip, by its name, as the model's inspector edits it.

```csharp
public record ClipSettings
```

## Remarks

**Kept in the model's sidecar**, in its `import` block: `"importAnimation": false` where clips are left out; `"loop"`, the names that loop; `"events"`, `"curves"`, `"markers"` and `"rootMotion"` by clip name; `"rootBone"`, the bone root motion is taken from; and `"clips"`, the clips cut from the file's takes ([`ClipSettings.Cuts`](abyss.core.clipsettings.md#cuts)). Nothing for the defaults (every clip imported, played once, with nothing on it).

**Not part of [`ImportSettings`](abyss.core.importsettings.md)**, a struct of numbers, as lists of names cannot cross that way: it crosses as the JSON [`ClipSettings.ToJson`](abyss.core.clipsettings.md#tojson) writes, which the engine's import reads beside it.

## Constructors

### ClipSettings

```csharp
public ClipSettings(bool Import, IReadOnlyList<string> Looped)
```

How a model's clips are imported, beside how its meshes are: whether they are at all, which of them loop, and the events, curves and sync markers on each. A setting of each clip, by its name, as the model's inspector edits it.

**Parameters**

- `Import`: Whether its clips are imported. Its skins are either way: a skin is how its meshes are drawn.
- `Looped`: The names of the clips that loop, in order; every other plays once.

**Kept in the model's sidecar**, in its `import` block: `"importAnimation": false` where clips are left out; `"loop"`, the names that loop; `"events"`, `"curves"`, `"markers"` and `"rootMotion"` by clip name; `"rootBone"`, the bone root motion is taken from; and `"clips"`, the clips cut from the file's takes ([`ClipSettings.Cuts`](abyss.core.clipsettings.md#cuts)). Nothing for the defaults (every clip imported, played once, with nothing on it).

**Not part of [`ImportSettings`](abyss.core.importsettings.md)**, a struct of numbers, as lists of names cannot cross that way: it crosses as the JSON [`ClipSettings.ToJson`](abyss.core.clipsettings.md#tojson) writes, which the engine's import reads beside it.

## Properties

### Import

```csharp
public bool Import { get; init; }
```

Whether its clips are imported. Its skins are either way: a skin is how its meshes are drawn.

### Looped

```csharp
public IReadOnlyList<string> Looped { get; init; }
```

The names of the clips that loop, in order; every other plays once.

### Default

```csharp
public static ClipSettings Default { get; }
```

Every clip imported, each to play once: what a model nobody configured has.

### Events

```csharp
public IReadOnlyDictionary<string, IReadOnlyList<ClipEvent>> Events { get; init; }
```

The events on each clip that has any, by its name, each list in the order of its times.

### Curves

```csharp
public IReadOnlyDictionary<string, IReadOnlyList<ClipCurve>> Curves { get; init; }
```

The curves on each clip that has any, by its name.

### Markers

```csharp
public IReadOnlyDictionary<string, IReadOnlyList<ClipMarker>> Markers { get; init; }
```

The sync markers on each clip that has any, by its name, each list in the order of its times.

### Skeleton

```csharp
public AssetGuid Skeleton { get; init; }
```

The model whose skeleton these clips are for, by its identity, where they are another's - an animation exported on its own beside its model - or none for the file's own: what the clips' picture plays them on, and whose bones the Inspector lists theirs against. The editor's alone, kept in the sidecar as `"skeleton"`: the import never reads it, and an animator plays a clip on whatever skeleton it is over, its bones found by their names.

### RootMotion

```csharp
public IReadOnlyDictionary<string, RootMotionParts> RootMotion { get; init; }
```

What each clip's root motion takes out of its root bone and gives its animator's entity, by its name: only clips that take something.

### RootBone

```csharp
public IReadOnlyList<string> RootBone { get; init; }
```

The bone a clip's root motion is taken from, by the names of the nodes from the model's root down to it; none for the skeleton's top bone, which the import finds.

### Cuts

```csharp
public IReadOnlyList<ClipCut> Cuts { get; init; }
```

The clips cut from the file's takes, in order: a take one of them names is cut into those that name it, each by its own name, and any other is a clip of its own, whole, by the take's name. None for a model whose clips are its takes as the file names them.

### SaysNothing

```csharp
public bool SaysNothing { get; }
```

Whether these are the defaults.

## Methods

### WithName

```csharp
public ClipSettings WithName(string clip, string name)
```

These settings with a clip called `name` instead: its cut, or for a take imported whole a cut of all of it, named so; and its loop, events, curves, sync markers and root motion with it. A whole take named back as its file names it needs no cut, and has none.

**Parameters**

- `clip`: The clip, by its name now.
- `name`: What it is to be called.

### WithCut

```csharp
public ClipSettings WithCut(string? clip, ClipCut cut)
```

These settings with a clip cut as `cut` says - its take, its start and its end - in place of `clip`'s cut, or of the whole take it was; a clip added where `clip` is null, after its take's whole clip where the take had no cut.

**Parameters**

- `clip`: The clip, by its name now; null for a new one.
- `cut`: How it is cut, and its name.

### WithoutClip

```csharp
public ClipSettings WithoutClip(string clip)
```

These settings without a clip cut from a take, and with nothing of it left: its loop, events, curves, sync markers and root motion.

**Parameters**

- `clip`: The clip, by its name.

### RootMotionOf

```csharp
public RootMotionParts RootMotionOf(string clip)
```

What a clip's root motion takes out of it, by its name; nothing for a clip that keeps its root bone's motion.

**Parameters**

- `clip`

### WithRootMotion

```csharp
public ClipSettings WithRootMotion(string clip, RootMotionParts parts)
```

These settings with a clip's root motion as given; nothing takes the clip's away.

**Parameters**

- `clip`: The clip, by its name.
- `parts`: What its root motion takes out of its root bone.

### MarkersOf

```csharp
public IReadOnlyList<ClipMarker> MarkersOf(string clip)
```

The sync markers on a clip, by its name, in the order of their times; none for a clip with none.

**Parameters**

- `clip`

### WithMarkers

```csharp
public ClipSettings WithMarkers(string clip, IEnumerable<ClipMarker> markers)
```

These settings with a clip's sync markers as given, put in the order of their times; none takes the clip's away.

**Parameters**

- `clip`: The clip, by its name.
- `markers`: Its markers.

### CurvesOf

```csharp
public IReadOnlyList<ClipCurve> CurvesOf(string clip)
```

The curves on a clip, by its name; none for a clip with none.

**Parameters**

- `clip`

### WithCurves

```csharp
public ClipSettings WithCurves(string clip, IEnumerable<ClipCurve> curves)
```

These settings with a clip's curves as given; none takes the clip's away.

**Parameters**

- `clip`: The clip, by its name.
- `curves`: Its curves, each with its keys in the order of their times.

### EventsOf

```csharp
public IReadOnlyList<ClipEvent> EventsOf(string clip)
```

The events on a clip, by its name, in the order of their times; none for a clip with none.

**Parameters**

- `clip`

### WithEvents

```csharp
public ClipSettings WithEvents(string clip, IEnumerable<ClipEvent> events)
```

These settings with a clip's events as given, put in the order of their times; none takes the clip's away.

**Parameters**

- `clip`: The clip, by its name.
- `events`: Its events.

### Loops

```csharp
public bool Loops(string clip)
```

Whether a clip loops, by its name.

**Parameters**

- `clip`

### WithLoop

```csharp
public ClipSettings WithLoop(string clip, bool loops)
```

These settings with a clip looping, or not.

**Parameters**

- `clip`: The clip, by its name.
- `loops`: Whether it loops.

### ToJson

```csharp
public string? ToJson()
```

What the engine's import reads: null for the defaults. The skeleton is the editor's, and left out.

### Equals

```csharp
public bool Equals(ClipSettings? other)
```

Whether two say the same, lists and events and all.

**Parameters**

- `other`

### GetHashCode

```csharp
public override int GetHashCode()
```
