# Animation clips

A clip is a stretch of animation that an Animator plays. Clips come with your models, or you make them in the editor as clip files. To choose which clip plays when, see [The Animator](animator.md).

## Two kinds of clip

| Kind | Where it comes from | Where you edit it |
| --- | --- | --- |
| A model's clip | Imported with a glTF, GLB or FBX file | The model's import settings in the **Inspector** |
| A clip file, `.anim` | Made in the editor | The **Animation** window |

Both kinds play the same way, and both can carry events, curves and sync markers.

## A model's clips

When a model has clips or a skin, its prefab has an **Animator** at its root (see [Models are prefabs](../concepts/scenes-and-prefabs.md#models-are-prefabs)).

### The Animation section

Pick the model in the **Project** panel and open the **Animation** tab of its import settings:

| Property | Description |
| --- | --- |
| **Import Animation** | Imports the model's clips. Off, only the skin is imported. |
| **Rig** | The joints the meshes bend by. Read only. |
| **Skeleton** | For a file of clips on their own, the model they're for. See [Clips for another model](#clips-for-another-model). |
| **Root Motion Bone** | The bone root motion comes from. See [Root motion](#root-motion). |
| A row per clip | The clip's name, length, frames, address and root travel, and **Loop**. |
| **＋ Clip** | Cuts another clip from one of the file's takes. |

**Loop** starts off. Tick it for a cycle, such as a walk.

Click **Apply** to save the changes in this tab, including events, curves and sync markers, or **Revert** to discard them.

### Naming and cutting clips

A model file holds its animations as takes, with names like `Take 001` or `Armature|Walk`. Each take comes in as one clip of the same name.

- **Rename a clip.** Double-click its name, press F2 (Enter on a Mac), or right-click it and choose **Rename**. Press Enter to confirm or Esc to cancel. A name must be unique and can't contain `#`.
- **Cut a clip.** Pick it and set its **Frames**, the first and last frame of its take.
- **Split a take.** Click **＋ Clip** and pick the take. Rename the new clip and set its frames, such as 0 to 30 for Idle and 31 to 60 for Walk.
- **Remove a clip.** Right-click it and choose **Remove**. A take's only clip can't be removed, so to import none, turn off **Import Animation**.

When you click **Apply**, controllers that play a renamed clip are updated. The clip's generated address changes with its name, so update your code.

In the Project panel, the arrow on a model's tile shows its clips. Click one to open it in the Inspector, or drag it onto an animator state's **Clip** slot.

### The timeline and the preview

Click a clip's name in the Animation tab to open its timeline. It has **Play** and the **Event**, **Sync** and **Curve** buttons over a ruler. Click or drag on the ruler to move the playhead. Under it are lanes for [events](#events), [sync markers](#sync-markers) and each [curve](#curves).

The preview at the bottom of the Inspector shows the model at the playhead. Drag to turn it, and use the wheel to zoom.

### Clips for another model

A clip moves bones by name, so it plays on any model whose bones are named alike. You can export a rig and its clips as separate files.

Set the clip file's **Skeleton** to the model the clips are for. The preview then plays them on that model, and each clip lists its **Bones**. *None of its name*, in amber, marks a bone the model doesn't have.

### Root motion

Use root motion for clips that carry the character forward, as they were captured. The import takes the travel out of the root bone, and the Animator moves the entity by it. The character moves at the pace its feet set.

The root bone is the skeleton's top moving bone, such as the hips. To use another, pick it in **Root Motion Bone**. A model with no skin, such as a door, needs you to pick one.

Each clip's row shows its root travel, such as *travels 1.4 m, turns 90° left*. Click a clip's name to see its **Root Motion** boxes:

| Property | Description |
| --- | --- |
| **Moves** | Travel along the ground, on X and Z. |
| **Turns** | Turning about the up axis. |
| **Height** | Rising and falling on Y. |

All three start off. What you tick is taken out of the bone when you click **Apply**, and the rest stays in the clip. In the editor, root motion moves nothing until you press **Play**.

To move the entity, tick **Apply Root Motion** on the Animator (see [Animator](animator.md#animator)). Only the controller's first layer moves it. The entity moves along its own heading and at its own scale.

`world.RootMotionOf(animator)` returns what the clips moved the animator by on the last frame, even with Apply Root Motion off.

With Apply Root Motion ticked, a Character Controller 3D on the Animator's entity, or above it, moves through physics by the root motion. See [Character Controller 3D](../physics-3d/characters.md#root-motion). A package can take root motion for its own component. It calls `world.ClaimRootMotion(component)` once, then `world.TakeRootMotion(entity)` for each entity.

## Clip files

A clip file is an `.anim` file in your assets. To make one:

- In the **Project** panel, choose **Animation Clip** in the **+** menu, or **New Animation Clip** in a folder's right-click menu. This makes `NewAnimation.anim` at 12 samples a second, looping.
- In the **Animation** window, click **Create**.
- Drag several images or slices into the scene (see [Clips for sprites](#clips-for-sprites)).

Pick a clip file to see its **Frames** and **Length** in the Inspector, and set its **Samples** and **Loop**. Double-click it to open it in the Animation window.

The file is JSON:

```json
{
  "abyssClip": 2,
  "samples": 12,
  "loop": true,
  "frames": [
    { "time": 0, "image": "sprites/coin.png", "guid": "bd0682ba36624411a3b60ffee2585e2a", "slice": "e1f027e90c274848" },
    { "time": 0.08333, "image": "sprites/coin.png", "guid": "bd0682ba36624411a3b60ffee2585e2a", "slice": "11ee6444f37c5ed7" }
  ],
  "events": [ { "time": 0.5, "type": "Footstep", "fields": { "Foot": 1 } } ],
  "curves": [ { "field": "Footing.Plant", "smooth": true, "keys": [[0, 0], [0.5, 1, "constant"], [0.75, 0]] } ],
  "markers": [ { "time": 0, "name": "LeftDown" } ]
}
```

## The Animation window

Choose **Window ▸ Animation** (Ctrl+6) to edit clip files on a timeline.

The window follows the entity picked in the **Hierarchy**, or the nearest Animator above it, and lists the clips of its controller. Pick a clip from the list at the left of the toolbar. A model's clip is grayed, and **Show Model** finds the model. **Create New Clip** adds a clip.

For an entity with nothing to animate, click **Create**. This makes a clip named after the entity in the scene's folder and adds a state for it to the controller. If the entity has no Animator or controller, the editor makes them.

### The toolbar

| Control | Description |
| --- | --- |
| The clip list | Picks the clip to edit. |
| **Record** | Keys what you change on a UI element. See [UI elements](#ui-elements). |
| **Curves** | Switches between the dopesheet and the Curves view. |
| Start, frame back, **Play**, frame on, end | Move the playhead, or play the clip. |
| The frame number | The playhead's frame, from 0. |
| **Samples** | The clip's frames per second. |
| **Loop** | Whether the clip loops. |
| **Event** and **Sync** | Add an event or a sync marker at the playhead. |

### The dopesheet

The ruler counts seconds and frames, so `1:06` is one second and six frames. Click or drag on it to move the playhead.

The rows, from the top, are a summary row with a diamond at each key, **Sprite.Image** with the sprite's frames, **Events**, **Sync**, and each curve. A curve's row shows its value at the playhead. Change the value to key it there.

To work with keys, frames and markers:

- Click to pick one. Ctrl+click adds or removes, and Shift+click picks a range.
- Drag on empty space to pick with a rectangle.
- Drag the selection to move it by whole frames. Alt+drag copies it. Escape cancels the drag.
- Double-click on empty space to add a key.
- Right-click for **Add Key**, **Delete**, **Copy**, **Paste**, **Smooth**, **Linear** and **Constant**.
- Right-click a row's name for **Add Key** or **Remove Property**.

| Key | Description |
| --- | --- |
| Delete | Deletes the selection. |
| Ctrl+C, Ctrl+V | Copies, and pastes at the playhead. |
| Ctrl+A | Picks everything. |
| K | Keys the picked rows, or every curve, at the playhead. |
| Comma, Period | A frame back or on. With Alt, to the previous or next key. |
| Home, End | To the first or last frame. |
| Space | Plays or stops. |
| F | Fits the selection, or the whole clip. |
| Escape | Clears the selection. |

The wheel scrolls the rows. Ctrl+wheel zooms the timeline, and Shift+wheel or the middle button pans it.

**Curve**, under the rows, adds a curve. Below it, the window shows what you picked. Every edit is saved to the clip file straight away, and Ctrl+Z undoes it.

### The Curves view

**Curves** in the toolbar shows a graph of the picked rows, or every curve, each in its own color.

Pick keys as on the dopesheet, and drag them in time and value. Hold Shift to move along one axis, or Alt to copy. Double-click to key the nearest curve. The wheel zooms the values and the middle button pans them. Ctrl and Shift with the wheel zoom and pan time. F fits both.

Right-click a key to set how the curve goes on to the next key:

| Choice | Description |
| --- | --- |
| **Smooth** | Along a curve. |
| **Linear** | In a straight line. |
| **Constant** | Holds the value, then jumps. The key is drawn as a square. |

### Sprite frames

Drop images or slices from the Project panel onto the **Sprite.Image** row to add frames. They go one frame apart in name order (`walk_2` before `walk_10`), and replace frames already there.

## Events

An event is a moment in a clip that your code hears, such as a foot landing. It's a struct marked `[AnimationEvent]` (see [Animation events in code](animator.md#animation-events-in-code)).

1. Move the playhead to the moment.
2. Click **Event** and pick the event.
3. Fill in its fields under the lanes. Drag its mark to move it.

An event fires each time the clip passes it, on every loop. During a fade, only the clip with the most weight fires events, so a footstep plays once. The preview fires no events.

## Curves

A curve writes a field of a component on the Animator's entity as the clip plays. `MyGame.Footing.Plant` is the `Plant` field of the `Footing` component, and `Footing.Plant` works too if no other component has that name.

**Curve** lists the numbers and flags of your C# components, and the blend shapes of the meshes under the Animator (see [Keying blend shapes](../graphics/blend-shapes.md#keying-blend-shapes)). Pick one to add a curve with a key at the playhead. With a curve picked, **Smooth** curves it through its keys, and **+ Key** keys it at the playhead.

The field holds the curve's value at the clip's time. Whole numbers are rounded, and a flag is on from 0.5. During a fade, the values mix by weight. A system reads the value from the last frame.

Use curves to give your systems data, such as whether a foot is planted:

```csharp
[AbyssComponent]
public partial struct Footing
{
    public float Plant;   // keyed by the Walk and Run clips
}
```

## Sync markers

A sync marker names a moment in a clip, such as `LeftDown` when the left foot lands. Markers with the same name on two clips mark the same moment.

Click **Sync**, then pick a name or type a new one and press Enter. The marker goes at the playhead. Drag it to move it, or pick it to rename or remove it.

When an Animator fades between two clips with markers, the new clip starts at the matching point, so a walk fading into a run keeps its feet in step. A cut starts the new clip at the beginning.

## Clips for sprites

Ctrl+click several images or slices in the **Project** panel and drag them onto the **Scene** panel or the **Hierarchy**. The editor makes a sprite with an Animator, a controller, and a clip of the frames at 12 frames a second, looping. The clip is named after the first image, such as `walk.anim` for `walk_0.png` to `walk_7.png`. See [Sprites](../2d/sprites.md).

## UI elements

To animate a UI document's elements, put an Animator on an element and use clip files. With an element picked, the Animation window works on the elements under its Animator:

- **Add Property** lists what a clip can animate: **Position**, **Scale**, **Rotation**, **Opacity** (with a [UI Opacity](../ui/documents.md#transform-and-opacity)), **Background Color**, **Border Color**, **Text Color**, **Image Color**, **Left**, **Top**, **Width** and **Height**.
- **Record** keys what you change in the Inspector or on the canvas. It turns the button and ruler red.
- The canvas shows the clip at the playhead without changing the document.

When no clip writes a value, it goes back to the style sheet's value. **Create** on an element ticks its Animator's **Unscaled Time**, so a menu animates while the game is paused. See [UI documents](../ui/documents.md).

## Clips in code

Load a clip by its key once its model or clip file is addressable (see [Keys in code](../concepts/assets.md#keys-in-code)). A model's clips have keys under the model's key:

```csharp
ClipId run = context.Assets.LoadClip(Addresses.Characters.Fox.Run);   // the clip Run of characters/fox.glb
ClipId walk = context.Assets.LoadClip(Addresses.Sprites.Walk);         // sprites/walk.anim
context.Assets.Release(walk);                                          // gives back one load
```

A clip can play as soon as it's loaded. Loads are counted. See [Playing clips from code](animator.md#playing-clips-from-code).

Clips your scenes play through a controller don't need to be addressable. A build packs each controller with its clips.

## Notes

- A clip finds a bone by its full path, then by a path that ends the same way, then by its name.
- Events on clips keep the struct's old name if you rename it. `[AnimationEvent(Name = "...")]` sets the name clips use.
- `world.TakeRootMotion` returns the travel in world space and the turning since the last call.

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
