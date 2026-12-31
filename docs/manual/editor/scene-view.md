# The Scene view

The Scene view shows your scene through the editor's own camera. You use it to select entities and move, rotate and scale them. Open it with **Window ▸ Scene** (Ctrl+1). On a Mac, use Cmd in place of Ctrl.

## The toolbar

| Button | Key | Description |
| --- | --- | --- |
| **Move**, **Rotate**, **Scale** | W, E, R | Moves, rotates or scales the selection. |
| **Rect** | T | Moves, rotates and resizes with a rectangle. See [The Rect tool](#the-rect-tool). |
| **Center** / **Pivot** | Z | Puts the handle at the center of the selection, or on the entity you selected last. |
| **Local** / **Global** | X | Aligns the handle with the entity you selected last, or with the world. |
| Magnet | | Snaps without holding Ctrl. See [Snapping](#snapping). |
| **Grid** | | Shows a grid one unit apart. On a terrain, it follows the ground. Its lines turn dark over bright ground. |
| **Sky** | | Shows the game camera's sky and fog. See [The sky](#the-sky). |
| **Lighting** | | Uses the scene's lights or the editor's. See [Lighting](#lighting). |
| **Gizmos** | | Shows the icons of lights and cameras, the shapes of what you selected, and the lines your game draws. Turn it off to see the scene as the game shows it. The selection's handles stay. |
| **Bones** | | Draws the bones of every skinned mesh. Click a bone to select its joint. |
| **2D** | 2 | Looks at the XY plane from the front, with +Y up. In this view, right-drag pans. |
| **Wireframe**, **Shaded Wireframe**, **Shaded** | | Draws triangle edges, faint edges over the shading, or the scene as the game does. |

When you select one entity with a Tilemap, painting tools appear after **Rect**. See [Tilemaps](../2d/tilemaps.md).

## Move around

| Action | Result |
| --- | --- |
| Hold the right mouse button | Fly. The mouse turns the camera, W, A, S and D move it, and E and Q move up and down. Shift goes faster. |
| Alt + left-drag | Orbit around the pivot. |
| Middle-drag | Pan. |
| Mouse wheel | Zoom toward the pivot. Hold Alt to zoom toward the pointer. |
| F, or double-click a row in the Hierarchy | Frame the selection. |

While you fly, turn the wheel to set the speed. The gizmo in the top-right corner shows which way the view faces. Click a cone to view from that side, or the cube to switch between perspective and orthographic.

### Line up with the view

These commands are in the **Entity** menu and the Hierarchy's row menu.

| Command | Shortcut | Description |
| --- | --- | --- |
| **Move to View** | Ctrl+Alt+F | Moves the selection to the center of the view. |
| **Align with View** | Ctrl+Shift+F | Moves and rotates the selection to match the view. Use it to make a camera see what the Scene view sees. |
| **Align View to Selected** | | Moves the view to the entity you selected last, looking the way it faces. |

## Select entities

| Action | Result |
| --- | --- |
| Click | Selects the outermost prefab instance under the pointer. Click again to select the entity itself, then each entity behind it. |
| Shift+click | Adds to the selection. |
| Ctrl+click | Adds to or removes from the selection. |
| Drag from empty space | Selects everything visible in the rectangle. |

Click an icon, such as a light's or a camera's, to select its entity. Hidden entities can't be selected. While the Scene view has focus, Delete, Ctrl+D, and cut, copy and paste work as in the Hierarchy. See [Rename, copy and delete](hierarchy.md#rename-copy-and-delete).

When you select a Particle Emitter, an overlay in the bottom-right corner lets you play, pause, **Restart** and **Stop** it. See [Particle Emitter](../effects/particle-emitter.md).

## Move, rotate and scale

| Tool | Drag |
| --- | --- |
| **Move** | An arrow to move along its axis, or a square to move across two axes. |
| **Rotate** | A circle to rotate around its axis, the outer circle to rotate around the view direction, or inside to rotate freely. |
| **Scale** | An axis to scale along it, or the center cube to scale evenly. |

Ctrl+Z undoes a drag, and Escape cancels it while you drag.

## Snapping

Hold Ctrl while you drag a handle to snap it. By default, Move snaps to 0.25 meters, Rotate to 15 degrees and Scale to 0.1.

With the magnet on, handles snap without Ctrl. To change the steps, click the arrow beside the magnet. They're shared with everyone on the project.

## The Rect tool

The Rect tool (T) draws a rectangle around the selection.

| Drag | Result |
| --- | --- |
| A corner or a side | Resizes from the opposite corner or side. Hold Shift to keep proportions. |
| Just outside a corner | Rotates around the pivot. |
| Inside the rectangle | Moves. |
| The pivot circle | Moves the pivot. On a sprite, this sets its **Pivot**. |

On a sprite, the Rect tool changes its **Size**, so a 2D collider that follows the size follows too.

## Edit a component's shape

Some selected components draw their shape with dots you can drag, such as a light's range or a camera's field of view. Others have a button at the top of their Inspector section, such as **Edit Collider** or **Edit Points**.

1. Click the button.
2. Drag a dot to move it. Click a line between two dots to add a dot, or hold Ctrl and click a red dot to delete it.
3. Press Escape to stop.

## The sky

**Sky** is on by default. It draws the game camera's [Sky](../graphics/cameras.md#sky) or [Skybox](../graphics/cameras.md#skybox) behind the scene, and lights the scene with the Skybox as the game does. A Sky brings its [sun](../graphics/sun.md) and the sun's [light shafts](../graphics/sun.md#light-shafts). It also draws the camera's [Clouds](../graphics/clouds.md), [Distance Fog](../graphics/cameras.md#distance-fog) and [Volumetric Fog](../graphics/cameras.md#volumetric-fog), in the perspective view only.

## Lighting

**Lighting** is on by default, so the Scene view uses the scene's own lights. Turn it off to light the scene with two editor lights that turn with the view. Use it to work in a dark level. The Game view and the built game keep their lighting. See also [2D lights](../2d/lights-2d.md).

## Drop files into the scene

Drag a file from the Project panel into the Scene view.

| File | Result |
| --- | --- |
| Prefab or model | Places an instance on the surface under the pointer, or on the ground. |
| Image, or one slice of an image | Creates a sprite. |
| Several images or slices | Creates a sprite that plays them as frames. See [Sprites](../2d/sprites.md). |
| Material | Assigns it to the mesh under the pointer. |

## Draw from your code

Your game can draw lines that appear only in the Scene view, while **Gizmos** is on. In C#, a system in an `[EditorOnly]` plugin draws with `context.Gizmos`. In Rust, use Bevy's `Gizmos`. See [Plugins](../concepts/csharp.md#plugins) and [Rust in a game](../concepts/rust.md).

## In the Scripting API

- [Gizmos](../../api/abyss.core.gizmos.md) and [EditorSelection](../../api/abyss.core.editorselection.md): lines in the Scene view, and the selection.
- [Schedule.EditInScene](../../api/abyss.core.schedule.md#editinscenet), [SceneEditHandles](../../api/abyss.core.sceneedithandles.md) and [SceneEdit](../../api/abyss.core.sceneedit.md): your own dots on a component's shape.
- [World.DrawInScene](../../api/abyss.core.world.md#drawinscene) and [World.DrawInScene2D](../../api/abyss.core.world.md#drawinscene2d): triangles and lines drawn in the Scene view. A built game draws none.

## See also

- [The Hierarchy](hierarchy.md)
- [The Inspector](inspector.md)
- [Scenes and prefabs](../concepts/scenes-and-prefabs.md)
- [The Game view](game-view.md)
