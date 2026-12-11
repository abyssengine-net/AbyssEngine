# Sprites

A sprite draws an image, or part of one, flat in the world. Use sprites for the characters, items and level art of a 2D game.

## Make a sprite

- Choose **Entity ▸ 2D Object ▸ Sprite**, or one of the white shapes for blocking out a level.
- Or drag an image, or a slice of a [sprite sheet](#sprite-sheets-and-the-sprite-editor), from the **Project** panel onto the **Scene** panel or the **Hierarchy**.

Only a 2D camera draws sprites. See [The 2D camera](#the-2d-camera).

## Images for sprites

Pick an image in the **Project** panel, set these import settings in the **Inspector**, and click **Apply**.

| Property | Description |
| --- | --- |
| **Texture Type** | Set it to **Sprite (2D and UI)**. |
| **Sprite Mode** | **Single** draws the whole image. **Multiple** cuts it into slices. |
| **Pixels Per Unit** | Image pixels per world unit. The default is 100. |

For pixel art, set **Filter Mode** to **Point** and use the same Pixels Per Unit for every image. See [Textures](../graphics/textures.md) for the other settings.

## Sprite

| Property | Description |
| --- | --- |
| **Image** | The image, slice or built-in shape it draws. |
| **Material** | A material whose shader draws the sprite its own way, or **None**. See [Sprite materials](#sprite-materials). |
| **Color** | A tint multiplied over the image. |
| **Flip** | **X** mirrors it left to right, **Y** top to bottom. |
| **Draw Mode** | **Simple** stretches the image over the Size, **Scaled** keeps its proportions, **Sliced** keeps its corners at their size in the image, and **Tiled** repeats it at its own size. A Sliced sprite's corners grow up to **Max Corner Scale** times their size, and shrink when the sprite is smaller than its image. **Stretch Value** multiplies the size of a tile, and of a Sliced sprite's sides and center when they tile. |
| **Size** | The drawn size in world units. Right-click it and choose **Use the Image's Size** to reset it. |
| **Pivot** | The point the sprite turns about and is placed by. 0 is the middle and 0.5 an edge. |
| **Sorting Layer** | The layer it's drawn on. See [Draw order](#draw-order). |
| **Order in Layer** | On one layer, a higher number draws over a lower one. |

Drag a sprite's sides with the Rect tool (T) to change its **Size** without scaling it.

## Sprite sheets and the Sprite Editor

A sprite sheet is one image cut into slices, such as the frames of a character or the tiles of a level. Each slice has a name, a rectangle, a pivot and a border.

1. Pick the image in the **Project** panel.
2. Set **Texture Type** to **Sprite (2D and UI)** and **Sprite Mode** to **Multiple**.
3. Click **Apply**.
4. Click **Sprite Editor**.
5. Click **Slice**, choose **Grid By Cell Size**, **Grid By Cell Count** or **Automatic**, and click **Slice** at the bottom of the menu.
6. Click **Apply** to save the slices.

Slices are named after the image and numbered from the top left, such as `coins_0`. When you cut again, a new slice over an old one keeps its name, pivot and border, and the sprites that draw it stay on it. You can also drag slices by hand.

To draw a slice, click the arrow on the image in the **Project** panel to show its slices. Drag one onto the **Scene** panel, the **Hierarchy** or a sprite's **Image** slot.

## Animated sprites from slices

1. Ctrl+click several images or slices in the **Project** panel.
2. Drag them onto the **Scene** panel or the **Hierarchy**.

The editor makes a sprite with an Animator, an animator controller and a looping `.anim` clip of the frames in name order, at 12 frames a second. See [Animation clips](../animation/clips.md#clips-for-sprites).

## The 2D camera

**Entity ▸ Camera ▸ Camera 2D** makes a 2D camera, and the **2D** scene template starts with one. Its **Size** of 5 shows 10 world units from bottom to top. See [2D cameras](cameras-2d.md) for pixel art, following and parallax.

## Draw order

Sprites don't hide each other by depth. These decide what draws on top, in order:

1. **Sorting Layer**. A layer further down the list draws over the ones above it.
2. **Order in Layer**. A higher order draws over a lower one.
3. **Sort Axis**, for sprites with the same layer and order.

Tilemaps, and particles, trails and lines drawn flat, sort the same way.

### Sorting layers

Edit the layers in **Edit ▸ Project Settings ▸ Layers**, under **Sorting Layers**. Every sprite starts on **Default**. When you remove a layer, its sprites draw on Default. Sorting layers are separate from the entity **Layers** that decide what a camera draws (see [Layers](../scripting/layers.md)).

### Sort Axis

**Sort Axis** orders sprites with the same layer and order by their pivots. **Z**, the default, draws the sprite further along +Z on top. **Y** draws the lower sprite on top, for a game seen from above. Give characters a **Bottom** pivot for it.

## Sorting Group

A **Sorting Group** on a character's top entity makes the entity and its children sort as one, so a tree can't draw between its body and its sword. Inside the group, sprites sort as usual.

| Property | Description |
| --- | --- |
| **Sorting Layer** | The layer the group draws on. |
| **Order in Layer** | The group's order on that layer. |
| **Sort At Root** | Sorts the group as if it had no parent group. |

## Sprite materials

A material can draw a sprite its own way, such as a hit flash, an outline, a dissolve or a palette swap. Its shader starts from the sprite as it's drawn without one, so the Image, Color, Flip, Draw Mode and Pivot still apply, and so do sorting layers, 2D lights and Unlit 2D.

1. In the `shaders` folder, choose **+ ▸ Shader ▸ Sprite**.
2. In your assets, choose **+ ▸ Material** and pick the new shader in its **Shader** list.
3. Drop the material on the sprite's **Material** slot, or pick it there.

The material's Inspector shows it on a white square sprite as you change its values.

A new Sprite shader has a **Color** that tints the sprite and a **Flash** that turns it toward **Flash Color**: at 1, the sprite is a silhouette of that color. See [A sprite's shader](../graphics/shaders.md#a-sprites-shader) to write your own. The Material slot lists only materials running a sprite's shader. A material running a mesh's or a UI shader draws the sprite magenta, and the **Logs** panel says why.

Every sprite drawn with one material shares its values. To flash one enemy, give it a copy:

```csharp
MaterialId flash = context.Assets.CopyMaterial(enemyMaterial);
context.Assets.Set(flash, Shaders.Enemy.Flash, 1f);   // shaders/enemy.wesl, made from the Sprite shader
context.Commands.SetMaterial(enemy, flash);   // the system declares AndSetMaterial
```

## Unlit 2D

When a scene has a 2D light, what no light reaches is dark (see [2D lights](lights-2d.md)). **Unlit 2D** draws an entity as bright as its art, such as a far background or a glowing sign. It has no properties. It works on sprites, Tilemaps, 2D meshes and flat particle emitters.

## Sprites from code

Change a sprite's image from code that runs between frames, such as a flow (see [C# in a game](../concepts/csharp.md#code-that-is-not-a-system)):

```csharp
// coin: the sprite's entity.
ImageId coins = flow.Assets.LoadImage(Addresses.Sprites.Coins);
await flow.Loaded(coins);
flow.World.SetSpriteImage(coin, coins, "coins_3");   // a slice by its name
flow.World.SetSpriteImage(coin, coins);              // or the whole image
```

An addressable image cut into slices has a key for each slice under `Slices`, so a slice's name is checked when the game builds. `SetSpriteImage` takes one and loads its image:

```csharp
flow.World.SetSpriteImage(coin, Addresses.Sprites.Coins.Slices.Coins3);
```

`World.SpriteImage(entity)` returns the image a sprite draws, and `World.SpriteSize(entity)` its size in world units. The Sorting Layer and Order in Layer are the `layer` and `order` fields of the `SortingOrder` component, and `World.SortingLayerNamed` finds a layer by name (see [How C# sees a Rust component](../concepts/rust.md#how-c-sees-a-rust-component)).

## In the Scripting API

- [World](../../api/abyss.core.world.md): [SetSpriteImage](../../api/abyss.core.world.md#setspriteimage), [SpriteImage](../../api/abyss.core.world.md#spriteimage), [SpriteSize](../../api/abyss.core.world.md#spritesize) and [SortingLayerNamed](../../api/abyss.core.world.md#sortinglayernamed).
- [SpriteSheet](../../api/abyss.core.spritesheet.md), [SpriteSlice](../../api/abyss.core.spriteslice.md) and [SpriteMode](../../api/abyss.core.spritemode.md): an image's slices.
- [SliceAddress](../../api/abyss.core.sliceaddress.md): a slice's key.
- [SortingLayers](../../api/abyss.core.sortinglayers.md), [SortingLayer](../../api/abyss.core.sortinglayer.md) and [SortAxis](../../api/abyss.core.sortaxis.md): sorting layers and the Sort Axis.

## See also

- [Tilemaps](tilemaps.md)
- [2D cameras](cameras-2d.md)
- [2D lights](lights-2d.md)
- [Animation clips](../animation/clips.md)
