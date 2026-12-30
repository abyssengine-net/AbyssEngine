# Animation clips

A clip is a stretch of animation that an Animator plays. Clips come with your models, or you make them in the editor as clip files. Both kinds can carry events, curves and sync markers. To choose which clip plays when, see [The Animator](animator.md).

## A model's clips

When a model has clips or a skin, its prefab has an **Animator** at its root (see [Models are prefabs](../concepts/scenes-and-prefabs.md#models-are-prefabs)).

### The Animation section

Select the model in the **Project** panel and open the **Animation** tab of its import settings. Click **Apply** to save your changes there, including events, curves and sync markers.

| Property | Description |
| --- | --- |
| **Import Animation** | Imports the model's clips. Off, only the skin is imported. |
| **Rig** | The joints the meshes bend by. Read only. |
| **Skeleton** | For a file of clips on their own, the model they're for. See [Clips for another model](#clips-for-another-model). |
| **Root Motion Bone** | The bone root motion comes from. See [Root motion](#root-motion). |
| A row per clip | The clip's name, length, frames, address and root travel. Tick **Loop** for a cycle, such as a walk. |
| **＋ Clip** | Cuts another clip from one of the file's takes. |

### Naming and cutting clips

A model file holds its animations as takes, and each take comes in as one clip of the same name. To rename a clip, double-click its name. To split a take into several clips:

1. Click **＋ Clip** and pick the take.
2. Rename the new clip.
3. Set its **Frames**, the first and last frame of the take, such as 0 to 30 for Idle and 31 to 60 for Walk.

When you click **Apply**, controllers that play a renamed clip are updated. The clip's generated address changes with its name, so update your code. Click a clip's name to open its timeline, with lanes for [events](#events), [sync markers](#sync-markers) and [curves](#curves).

### Clips for another model

A clip moves bones by name, so it plays on any model whose bones are named alike. To keep a rig and its clips in separate files, set the clip file's **Skeleton** to the model the clips are for. Each clip then lists its **Bones**, with the ones the model doesn't have in amber.

### Root motion

Root motion takes the travel out of the root bone, and the Animator moves the entity by it, so the character moves at the pace its feet set. The root bone is the skeleton's top moving bone, such as the hips. For another bone, or a model with no skin such as a door, pick it in **Root Motion Bone**. Then click a clip's name and tick what to take out of the bone.

| Property | Description |
| --- | --- |
| **Moves** | Travel along the ground, on X and Z. |
| **Turns** | Turning about the up axis. |
| **Height** | Rising and falling on Y. |

To move the entity, tick **Apply Root Motion** on the [Animator](animator.md#animator). Only the controller's first layer moves it, and only during Play. A [Character Controller 3D](../physics-3d/characters.md#root-motion) on or above the Animator's entity moves by the root motion through physics. `world.RootMotionOf(animator)` returns what the clips moved the animator by on the last frame.

## Clip files

A clip file is an `.anim` file in your assets. To make one, choose **+ ▸ Animation ▸ Animation Clip** in the **Project** panel, click **Create** in the **Animation** window, or drag several images into the scene (see [Clips for sprites](#clips-for-sprites)). Select a clip file to set its **Samples** and **Loop** in the Inspector, or double-click it to open it in the Animation window.

### Editing a model's clip

A model's clip comes from the model file, so the Animation window can't change it. To edit one, unfold the model in the **Project** panel, select the clip and press Ctrl+D (**Duplicate**). This copies the clip into a clip file beside the model, named after the clip, such as `Walk.anim`. Then play the copy instead of the model's clip, in the controller's state or from code.

The copy keeps the clip's events, curves, sync markers, **Loop** and root motion. Bones' positions and scales become curves, and their turns are keyed as quaternions. Keys that the motion doesn't need are left out, so a clip from motion capture makes a small file. The copy plays as fast as the model's clip, and it blends with other clips the same way.

The copy is a clip of its own: exporting the model again doesn't change it.

## The Animation window

Choose **Window ▸ Animation** (Ctrl+6) to edit clip files on a timeline. The window follows the entity selected in the **Hierarchy**, or the nearest Animator above it, and lists the clips of its controller. A model's clip is grayed, and **Show Model** finds the model. To edit it, see [Editing a model's clip](#editing-a-models-clip).

For an entity with nothing to animate, click **Create**. This makes a clip named after the entity, in the folder open in the **Project** panel, and adds a state for it to the controller. If the entity has no Animator or controller, the editor makes them, the controller beside the clip.

While the window is open, the **Scene** view shows the selected clip at the playhead on the entities under the Animator. The scene itself doesn't change: saving it keeps the entities as they are.

### Animating entities

Click **Add Property** to animate a value of the Animator's entity or an entity under it:

- its **Position**, **Rotation** and **Scale**
- a sprite's **Color**, and a light's color, intensity and range
- a number, flag or vector of your C# components, on the Animator's entity or one under it, a vector's axes as one, and a `Quaternion` as a rotation
- a blend shape of a mesh under it (see [Keying blend shapes](../graphics/blend-shapes.md#keying-blend-shapes))
- a value of the material it is drawn with, under **Material** (see [Material values](#material-values))

The value is keyed at the playhead as it is now. Change it in its row at other moments to add keys.

While the window is open, the Inspector shows the values the clip animates as they are at the playhead, tinted. Change one there, or move, turn or scale the entity with a handle, and it is keyed at the playhead: a key there takes the new value, and between keys a key is added. Only what you changed is keyed, such as the one axis you moved along, and what the clip doesn't animate changes the entity itself. Turn on **Record** to key every value you change, with a property added where the clip has none.

Rotation is keyed as angles in degrees, as the Inspector shows them, so keys of 0 and 720 spin twice. A sprite turns about Z alone. The engine plays rotations as quaternions, so a fade from one clip to another turns the shortest way.

A `Quaternion` of your components is keyed as a rotation is: as its angles in degrees, X, Y and Z, or as quaternions. To key a 3D rotation as quaternions instead, right-click its row and choose **Quaternion**. Each key then turns to the next the shortest way, which keeps a free turn from wobbling. The rows under it show the angles at the playhead, and typing one keys the rotation there. The keys are converted: a key is made wherever any angle had one, and a turn of more than half a circle between two keys becomes the short way round. **Euler Angles** converts them back.

When no clip writes a value any more, it goes back to the scene's value, or to what your code set since. A field of your C# components keeps the last value a clip wrote.

### Material values

A clip can key a value of the material an entity is drawn with, such as a door's glow or a sign's fade: a value of your shader, or of Bevy's own surface, such as its **Color**, **Emissive**, **Metallic** or **Tiling**. A matrix isn't keyed. Values are named as your code sets them, such as `Shaders.Glow.Speed` and `Shaders.Standard.Color`, and a color is keyed in linear values, as the material holds it.

A material is shared by everything drawn with it, but a clip keys one entity. The first time a clip writes a value as the game plays, the entity gets its own copy of the material, and the clip changes only that copy. The entity keeps the copy, as one from `CopyMaterial` is kept, and `MaterialOf` gives it from the next frame. A tween of the copy wins over the clip while it runs (see [Tweens](tweens.md#materials)). The Scene view shows the clip on that entity alone too.

In the Inspector, the material's values the clip keys are shown at the playhead and tinted, and changing one keys it. Changing any other value changes the material itself, for everything drawn with it.

### The dopesheet

The ruler counts seconds and frames, so `1:06` is one second and six frames. Under it are rows for the sprite's frames, events, sync markers and each curve. Change a curve's value in its row to key it at the playhead. Drag selected keys to move them by whole frames, or Alt+drag to copy them. With one key selected, its time and value are at the end of the toolbar, to type exact numbers.

| Key | Description |
| --- | --- |
| K | Keys the selected rows, or every curve, at the playhead. |
| Comma, Period | A frame back or on. With Alt, to the previous or next key. |
| F | Fits the selection, or the whole clip. |

### The Curves view

**Curves** shows a graph of the selected rows, or every curve. Drag keys in time and value. Right-click a key to set how the curve goes on to the next key.

| Choice | Description |
| --- | --- |
| **Smooth** | Along a curve. |
| **Linear** | In a straight line. |
| **Constant** | Holds the value, then jumps. |

A selected key shows a handle on each smooth side. Drag a handle to set the key's slope. The same menu sets how the slopes work:

| Choice | Description |
| --- | --- |
| **Auto** | The slope follows the keys on either side. |
| **Flat** | The curve is level at the key. |
| **Free** | Both handles move together. |
| **Broken** | Each handle moves on its own. |

Dragging a handle of an **Auto** or **Flat** key makes it **Free**.

### Sprite frames

Drop images or slices from the Project panel onto the **Sprite.Image** row to add frames. They go one frame apart in name order (`walk_2` before `walk_10`), and replace the frames already there.

## Events

An event is a moment in a clip that your code hears, such as a foot landing. It's a struct marked `[AnimationEvent]` (see [Animation events in code](animator.md#animation-events-in-code)).

1. Move the playhead to the moment.
2. Click **Event** and pick the event.
3. Fill in its fields under the lanes.

An event fires each time the clip passes it, on every loop. During a fade, only the clip with the most weight fires events, so a footstep plays once.

A clip keeps each event by its struct's full name, such as `MyGame.Footstep`, so a package's `Footstep` is never taken for yours. If you rename the struct or move it to another namespace, its events on clips show no fields until you place them again.

## Curves

A curve writes a field of a component on the Animator's entity as the clip plays, such as `Footing.Plant`, the `Plant` field of a `Footing` component. In the Animation window, add one with **Add Property** (see [Animating entities](#animating-entities)). In a model's import settings:

1. Click **Curve**.
2. Pick a number or flag of your C# components, or a blend shape of a mesh under the Animator (see [Keying blend shapes](../graphics/blend-shapes.md#keying-blend-shapes)).
3. Change the value at other moments to add keys.

Whole numbers are rounded, and a flag is on from 0.5. During a fade, the values mix by weight. A system reads the value from the last frame.

## Sync markers

A sync marker names a moment in a clip, such as `LeftDown` when the left foot lands. When an Animator fades between two clips with markers of the same name, the new clip starts at the matching point, so a walk fading into a run keeps its feet in step.

1. Move the playhead to the moment.
2. Click **Sync**.
3. Pick a name or type a new one, and press Enter.

## Clips for sprites

Ctrl+click several images or slices in the **Project** panel and drag them onto the **Scene** panel or the **Hierarchy**. The editor makes a sprite with an Animator, a controller, and a looping clip of the frames at 12 frames a second, named after the first image. See [Sprites](../2d/sprites.md).

## UI elements

To animate a UI document's elements, put an Animator on an element and use clip files. With an element selected, the Animation window works on the elements under its Animator. **Add Property** lists what a clip can animate, such as the position, the size, the colors and the **Opacity** of a [UI Opacity](../ui/documents.md#transform-and-opacity). A value the clip animates is keyed when you change it in the Inspector or on the canvas, and **Record** keys every value you change.

When no clip writes a value, it goes back to the style sheet's value. **Create** on an element ticks its Animator's **Unscaled Time**, so a menu animates while the game is paused.

## Clips in code

Load a clip by its key once its model or clip file is addressable (see [Keys in code](../concepts/assets.md#keys-in-code)). A model's clips have keys under the model's key. Clips your scenes play through a controller don't need to be addressable.

```csharp
ClipId run = context.Assets.LoadClip(Addresses.Characters.Fox.Run);   // the clip Run of characters/fox.glb
context.Assets.Release(run);                                           // gives back one load
```

A clip can play as soon as it's loaded. See [Playing clips from code](animator.md#playing-clips-from-code).

## In the Scripting API

- [ClipId](../../api/abyss.core.clipid.md) and [ClipAddress](../../api/abyss.core.clipaddress.md): a loaded clip, and its key.
- [AnimationEventAttribute](../../api/abyss.core.animationeventattribute.md): a struct a clip fires as an event.
- [AssetAccess](../../api/abyss.core.assetaccess.md): clips loaded and released from a system.
- [AnimationClipFiles](../../api/abyss.core.animationclipfiles.md): clip files, by their extension.

## See also

- [The Animator](animator.md)
- [Models](../graphics/models.md)
- [Sprites](../2d/sprites.md)
- [Blend shapes](../graphics/blend-shapes.md)
