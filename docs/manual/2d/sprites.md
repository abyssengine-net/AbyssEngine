# Sprites

A sprite draws an image, or part of one, flat in the world. Use sprites for the characters, items and level art of a 2D game.

## Make a sprite

- Choose **Entity ▸ 2D Object ▸ Sprite**, or one of the white shapes for blocking out a level: **Square**, **Circle**, **Capsule**, **Triangle** or **Hexagon**. The same items are in the **Hierarchy** **+** menu.
- Drag an image, or a slice of a [sprite sheet](#sprite-sheets-and-the-sprite-editor), from the **Project** panel onto the **Scene** panel or the **Hierarchy**.

Only a 2D camera draws sprites. If a scene has none, the **Game** panel shows **No 2D camera: sprites are not drawn**. See [The 2D camera](#the-2d-camera).

## Images for sprites

Pick an image in the **Project** panel, set these import settings in the **Inspector**, and click **Apply**.

| Property | Description |
| --- | --- |
| **Texture Type** | Set it to **Sprite (2D and UI)**. |
| **Sprite Mode** | **Single** draws the whole image. **Multiple** cuts it into slices and shows a **Sprite Editor** button. |
| **Pixels Per Unit** | Image pixels per world unit. The default is 100, so a 64-pixel image is 0.64 units across. |

Physics 2D treats a unit as a meter, so pick a Pixels Per Unit that gives your characters a sensible size. For pixel art, set **Filter Mode** to **Point** and use the same Pixels Per Unit for every image. See [Textures](../graphics/textures.md) for the other settings.

## Sprite

| Property | Description |
| --- | --- |
| **Image** | The image or slice it draws. The list has the built-in shapes under **Built In**, then your images and their slices. A slice shows as `coins ▸ coins_3`. |
| **Color** | A tint multiplied over the image. |
| **Flip** | **X** mirrors it left to right, **Y** top to bottom. |
| **Draw Mode** | How the image fills the **Size**. See [Draw modes](#draw-modes). |
| **Size** | The drawn size in world units. It's grayed while it matches the image. To reset it, right-click it and choose **Use the Image's Size**. |
| **Pivot** | The point the sprite turns about and is placed by. Pick one of nine places, or type numbers: 0 is the middle, 0.5 an edge, and up is positive. A slice's pivot is set in the Sprite Editor. |
| **Sorting Layer** | The layer it's drawn on. **Add Sorting Layer...** opens the layer settings. See [Draw order](#draw-order). |
| **Order in Layer** | On one layer, a higher number draws over a lower one. |

### Draw modes

| Draw Mode | Description |
| --- | --- |
| **Simple** | Stretches the image over the Size. |
| **Scaled** | Fits the image into the Size and keeps its proportions, filling or fitting. |
| **Sliced** | Nine-slice drawing for panels and platforms. The corners keep their size, and the sides and middle stretch or tile. The border, in pixels, is set under it or comes from the slice. |
| **Tiled** | Repeats the image across the Size, along X, Y or both. |

### Resize a sprite in the Scene view

With the Rect tool (T), drag a side or corner of a sprite to change its **Size**. Its scale stays the same, so Sliced and Tiled sprites resize correctly. Hold Shift to keep the proportions, Alt to resize about the pivot, or Space to scale instead. With one sprite picked, drag the pivot circle to move the **Pivot**. It snaps to the nine places. A 2D collider on the sprite follows its Size. See [The Scene view](../editor/scene-view.md).

## Sprite sheets and the Sprite Editor

A sprite sheet is one image cut into slices, such as the frames of a character or the tiles of a level. Each slice has a name, a rectangle, a pivot and a border. The slices are saved in the image's `.abyss` file.

### Open an image in the Sprite Editor

1. Pick the image in the **Project** panel.
2. Set **Texture Type** to **Sprite (2D and UI)** and **Sprite Mode** to **Multiple**, then click **Apply**.
3. Click **Sprite Editor**.

You can also choose **Window ▸ Sprite Editor** (Ctrl+7), or double-click a slice in the Project panel. The wheel zooms, the middle or right button pans (or Alt and the left button), and F frames the image.

### Cut it by a grid or automatically

Click **Slice** at the top, choose the settings, then click **Slice** at the bottom of the menu.

| Property | Description |
| --- | --- |
| **Type** | **Grid By Cell Size**, **Grid By Cell Count** or **Automatic**. |
| **Pixel Size** | The cell size in pixels. The default is 64 by 64. |
| **Column & Row** | The number of columns and rows. |
| **Offset** | Where the grid starts, in pixels from the top left. |
| **Padding** | The gap between cells, in pixels. |
| **Keep Empty Rects** | Makes slices of empty cells too. |
| **Pivot** | The pivot each new slice gets. |

**Automatic** draws a rectangle around each patch of visible pixels. It joins patches that overlap and skips specks.

Slices are named after the image and numbered from the top left, such as `coins_0` and `coins_1`. When you cut again, a new slice that lies over an old one keeps its identity, pivot, border and name. Sprites and tiles that draw it stay on it.

### Edit slices by hand

- Click a slice to pick it. Drag inside it to move it, or drag a side or corner to resize it.
- Drag the pivot circle to move the pivot. It snaps to the nine places.
- Drag on an empty area to draw a new slice.
- Press Delete to remove the picked slice. Press Escape during a drag to cancel it.

The side of the panel shows the picked slice's **Name**, **Position**, **Size**, **Border** and **Pivot**, in pixels from the top left. The border is drawn in green.

The list at the top left switches the canvas to **Tile Shape**. See [Tile shapes](tilemaps.md#tile-shapes).

### Apply and Revert

Click **Apply** at the top right to save the slices. Sprites and Tilemaps that use them update. Until then, Ctrl+Z undoes, Ctrl+Y or Ctrl+Shift+Z redoes, and **Revert** discards your edits.

### Draw a slice

An image with slices has an arrow on its tile in the Project panel. Click it to show the slices. Drag a slice onto the Scene panel or the Hierarchy to make a sprite, or onto a sprite's **Image** slot. The sprite uses the slice's pivot and border.

## Animated sprites from slices

Ctrl+click several images or slices in the **Project** panel and drag them onto the **Scene** panel or the **Hierarchy**. The editor makes a sprite with an Animator, an animator controller, and an `.anim` clip of the frames in name order at 12 frames a second, looping.

The files go next to the first image. For `walk_0.png` to `walk_7.png`, the clip is `walk.anim`. To change the timing, open the clip in **Window ▸ Animation** (Ctrl+6). See [Animation clips](../animation/clips.md#clips-for-sprites).

## The 2D camera

**Entity ▸ Camera ▸ Camera 2D** makes a 2D camera, and **Add Component ▸ Camera 2D** adds one. The **2D** template in **File ▸ New Scene...** starts with one.

A 2D camera is orthographic with a **Size** of 5, so it shows 10 world units from bottom to top at any window size. Raise the Size to see more.

See [Cameras](../graphics/cameras.md) for the settings and [2D cameras](cameras-2d.md) for pixel art, following and parallax.

## Draw order

Sprites don't hide each other by depth. These decide what draws on top, in order:

1. **Sorting Layer**. A layer further down the list draws over the ones above it.
2. **Order in Layer**. A higher order draws over a lower one.
3. **Sort Axis**, for sprites with the same layer and order.

Tilemaps, and particles, trails and lines drawn flat, sort the same way.

### Sorting layers

Edit the layers in **Edit ▸ Project Settings ▸ Layers**, under **Sorting Layers**.

- **Default** is first, and every sprite starts on it.
- **+** adds a layer at the end, drawn over the others.
- Drag a layer by its handle to move it.
- Pick a layer and click the bin to remove it. Its sprites draw on Default.

Renaming or moving a layer doesn't change your scenes. The list is saved in `settings/sorting.json`. Sorting layers are separate from the entity **Layers** that decide what a camera draws (see [Layers](../scripting/layers.md)).

### Sort Axis

**Sort Axis** orders sprites with the same layer and order, by their pivots:

- **Z** (the default): the sprite further along +Z draws on top.
- **Y**: the lower sprite draws on top. Use it for a game seen from above, and give characters a **Bottom** pivot.

## Sorting Group

Each sprite sorts on its own, so a tree can draw between a character's body and its sword. Choose **Add Component ▸ Sorting Group** on the character's top entity, and the entity and its children sort as one. Inside the group, sprites sort as usual.

| Property | Description |
| --- | --- |
| **Sorting Layer** | The layer the group draws on. |
| **Order in Layer** | The group's order on that layer. |
| **Sort At Root** | Sorts the group as if it had no parent group. |

Groups can nest. A Sorting Group with a low order keeps a background of many sprites behind the level.

## Unlit 2D

When a scene has a 2D light, a 2D camera draws everything lit, and what no light reaches is dark (see [2D lights](lights-2d.md)). **Add Component ▸ Unlit 2D** draws an entity as bright as its art, such as a far background or a glowing sign.

It has no properties. It works on sprites, Tilemaps, 2D meshes and flat particle emitters, on its own entity only. An Unlit 2D sprite with a Shadow Caster 2D still casts shadows.

## Sprites from code

Change a sprite's image from code that runs between frames, such as a flow (see [C# in a game](../concepts/csharp.md#code-that-is-not-a-system)):

```csharp
// coin: the sprite's entity.
ImageId coins = flow.Assets.LoadImage(Addresses.Sprites.Coins);
await flow.Loaded(coins);
flow.World.SetSpriteImage(coin, coins, "coins_3");   // a slice by its name
flow.World.SetSpriteImage(coin, coins);              // or the whole image
```

`World.SpriteImage(entity)` returns the image a sprite draws, and `World.SpriteSize(entity)` its size in world units.

The Sorting Layer and Order in Layer are the `layer` and `order` fields of the `SortingOrder` component. `World.SortingLayerNamed` finds a layer by name. Write the fields as for any engine component (see [How C# sees a Rust component](../concepts/rust.md#how-c-sees-a-rust-component)):

```csharp
// In a plugin's Build: every entity with a Ghost component is drawn on the Foreground layer.
World world = schedule.World;
uint front = world.SortingLayerNamed("Foreground") ?? SortingLayers.Default;
ComponentLayout sorting = world.LayoutOf("SortingOrder");
ComponentField layer = sorting["layer"];
ComponentType<Ghost> ghost = world.Component<Ghost>();

schedule.Add("Ghosts in front", [sorting.Write(), ghost.Read()], context =>
{
    foreach (Chunk chunk in context.Chunks)
    {
        FieldView<uint> layers = chunk.GetFieldView<uint>(0, layer);
        for (int row = 0; row < layers.Length; row++)
        {
            layers[row] = front;
        }
    }
});
```

## Notes

- A sprite on a removed sorting layer shows the layer in amber and draws on Default.
- If you remove a slice, sprites that drew it draw the whole image, and the log says so.

## In the Scripting API

- [World](../../api/abyss.core.world.md): [SetSpriteImage](../../api/abyss.core.world.md#setspriteimage), [SpriteImage](../../api/abyss.core.world.md#spriteimage), [SpriteSize](../../api/abyss.core.world.md#spritesize) and [SortingLayerNamed](../../api/abyss.core.world.md#sortinglayernamed).
- [SpriteSheet](../../api/abyss.core.spritesheet.md), [SpriteSlice](../../api/abyss.core.spriteslice.md) and [SpriteMode](../../api/abyss.core.spritemode.md): an image's slices.
- [SortingLayers](../../api/abyss.core.sortinglayers.md), [SortingLayer](../../api/abyss.core.sortinglayer.md) and [SortAxis](../../api/abyss.core.sortaxis.md): sorting layers and the Sort Axis.

## See also

- [Tilemaps](tilemaps.md)
- [2D cameras](cameras-2d.md)
- [2D lights](lights-2d.md)
- [Animation clips](../animation/clips.md)
