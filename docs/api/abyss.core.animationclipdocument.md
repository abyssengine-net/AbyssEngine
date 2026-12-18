# AnimationClipDocument

Class in `Abyss.Core`, from `Abyss.Core`.

What a clip file says, to read and change; see [`AnimationClipFiles`](abyss.core.animationclipfiles.md).

```csharp
public sealed class AnimationClipDocument
```

## Properties

### Samples

```csharp
public float Samples { get; set; }
```

How many samples a second it has, which its frames are placed by.

### Loop

```csharp
public bool Loop { get; set; }
```

Whether it loops when nothing says otherwise.

### Frames

```csharp
public List<ClipFrame> Frames { get; }
```

Its frames, in the order of their times.

### Events

```csharp
public List<ClipEvent> Events { get; }
```

What it fires as it passes, in the order of their times.

### Curves

```csharp
public List<ClipCurve> Curves { get; }
```

The fields it writes as it plays.

### Orientations

```csharp
public List<ClipOrientation> Orientations { get; }
```

What it turns, keyed as whole rotations.

### Markers

```csharp
public List<ClipMarker> Markers { get; }
```

Its sync markers, in the order of their times.

### Root

```csharp
public ClipRootMotion? Root { get; set; }
```

The root motion of the model's clip it was copied from; null for any other.

### Length

```csharp
public float Length { get; }
```

How long it is, in seconds, as the engine plays it: as far as what is on it reaches - its last frame and a sample, its curves' and orientations' last keys, its events, its markers and its root motion's last key - and a sample at least.

## Methods

### Of

```csharp
public static AnimationClipDocument Of(IEnumerable<(string Image, AssetGuid Guid, ulong? Slice)> frames, float samples = 12)
```

A clip of `frames` one after another, a sample apart, at `samples` a second, looping: what images or slices dragged together make.

**Parameters**

- `frames`: Each frame's image, its identity and its slice, in the order they are shown.
- `samples`: How many samples a second.

### Copy

```csharp
public AnimationClipDocument Copy()
```

A copy, every list copied too.

### Parse

```csharp
public static AnimationClipDocument Parse(string text)
```

Reads a clip file's text: its frames, events and markers put in the order of their times.

**Parameters**

- `text`

**Exceptions**

- `FormatException`: It is not JSON, not a clip file, of a newer version, or of the wrong shape.

### Order

```csharp
public (int[] Curves, int[] Orientations) Order(Func<string, int> rank)
```

Puts its frames, events and markers in the order of their times, and its curves and orientations in the order an editor lists them: by what each animates, its path - the Animator's own first, an object before what is under it - then on one path by `rank` of a curve's field, then by the field's name; a track of orientations of a transform's rotation before a game's turn's. So a curve added goes where it is listed, not at the end of the file.

**Parameters**

- `rank`: Where a curve's field goes among one path's: lower first.

**Returns** Where each curve and each track of orientations is now, by where it was.

### Ordered

```csharp
public static IEnumerable<ClipCurve> Ordered(IEnumerable<ClipCurve> curves, Func<string, int> rank)
```

`curves` in the order [`Order`](abyss.core.animationclipdocument.md#order) puts a clip's: by path, the Animator's own first and an object before what is under it, then by `rank` of their fields, then by the field's name.

**Parameters**

- `curves`
- `rank`

### Order

```csharp
public void Order()
```

Puts its frames, events and markers in the order of their times, keeping the order of those at one time.

### Text

```csharp
public string Text()
```

The file's text: two spaces in, its keys in one order, a list with nothing in it left out, and root motion only where it has some.
