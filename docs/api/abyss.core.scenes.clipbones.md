# ClipBones

Class in `Abyss.Core.Scenes`, from `Abyss.Core`.

Which bone of a skeleton each bone a clip moves lands on, as the engine fits a clip to the skeleton of the animator playing it: by its path where the skeleton has it, else the bone whose path is the clip's with nodes at its top added or taken away, else the one bone of its name where the clip, too, moves only one of that name. So a clip of a file whose lone top node was folded into the model, `Dino_Center/Spine1`, lands on `Root/Dino_Center/Spine1` of a model of the same skeleton whose top was kept.

```csharp
public static class ClipBones
```

## Remarks

The engine's own is `abyss_core::model::animation::fit`; the two say the same.

## Methods

### Fit

```csharp
public static int[] Fit(IReadOnlyList<IReadOnlyList<string>> targets, IReadOnlyList<IReadOnlyList<string>> skeleton)
```

Where each of `targets`, a clip's bones by their paths, lands in `skeleton`, a model's nodes by theirs: its place there, or [`ClipBones.Nowhere`](abyss.core.scenes.clipbones.md#nowhere) - no bone of its name, or none decided, two of its name whose paths are not its own. The model's root, a path of no names, lands on a root of none if the skeleton lists one, and nowhere else.

**Parameters**

- `targets`
- `skeleton`

## Constants

### Nowhere

```csharp
public const int Nowhere = -1
```

What [`Fit`](abyss.core.scenes.clipbones.md#fit) says of a bone that lands nowhere.
