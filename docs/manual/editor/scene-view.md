# The Scene view

The Scene view shows your scene through the editor's own camera. You use it to select entities and move, rotate and scale them. Open it with **Window ▸ Scene** (Ctrl+1).

On a Mac, use Cmd in place of Ctrl for every shortcut on this page.

## The toolbar

| Button | Key | Description |
| --- | --- | --- |
| **Move** | W | Moves the selection. |
| **Rotate** | E | Rotates the selection. |
| **Scale** | R | Scales the selection. |
| **Rect** | T | Moves, rotates and resizes with a rectangle. See [The Rect tool](#the-rect-tool). |
| **Center** / **Pivot** | Z | Puts the handle at the center of the selection, or on the entity you selected last. |
| **Local** / **Global** | X | Aligns the handle with the entity you selected last, or with the world. |
| Magnet | | Snaps without holding Ctrl. The arrow beside it opens the snap steps. See [Snapping](#snapping). |
| **Sky** | | Shows the game camera's sky. See [The sky](#the-sky). |
| **Lighting** | | Uses the scene's lights or the editor's. See [Lighting](#lighting). |
| **Grid** | | Shows the grid. |
| **Bones** | | Draws the bones of every skinned mesh. |
| **2D** | 2 | Turns on the 2D view. See [The 2D view](#the-2d-view). |
| **Wireframe**, **Shaded Wireframe**, **Shaded** | | Sets the draw mode. See [Draw modes](#draw-modes). |

When you select one entity with a Tilemap, painting tools appear after **Rect**: **Select** (S), **Paint** (B), **Rectangle** (U), **Fill** (G), **Erase** (D) and **Pick** (I). See [Tilemaps](../2d/tilemaps.md).

The tool keys work anywhere in the editor except while you type or while a playing game has the keyboard. They work with any keyboard layout. The editor remembers the state of each toolbar button.

## Move around

| Action | Result |
| --- | --- |
| Hold the right mouse button | Fly. The mouse turns the camera, W, A, S and D move it, and E and Q move up and down. |
| Alt + left-drag | Orbit around the pivot. |
| Middle-drag | Pan. Hold Shift to pan four times faster. |
| Alt + right-drag | Zoom. |
| Mouse wheel | Zoom toward the pivot. Hold Alt to zoom toward the pointer. |
| Arrow keys | Move the camera. |
| F, or double-click a row in the Hierarchy | Frame the selection. |
| Keypad 5 | Switch between perspective and orthographic. |

While you fly, hold Shift to go five times faster, and turn the wheel to set the speed from 0.01x to 2x. Press Escape to stop. In an orthographic view, the right button orbits instead.

Each scene opens with the view where you left it. The editor saves views in `cache/scene-views.json`.

### Line up with the view

These commands are in the **Entity** menu and the Hierarchy's row menu.

| Command | Shortcut | Description |
| --- | --- | --- |
| **Move to View** | Ctrl+Alt+F | Moves the selection to the center of the view. |
| **Align with View** | Ctrl+Shift+F | Moves and rotates the selection to match the view. Use it to make a camera see what the Scene view sees. |
| **Align View to Selected** | | Moves the view to the entity you selected last, looking the way it faces. |

In the 2D view, these commands keep depth and rotation.

## Select entities

| Action | Result |
| --- | --- |
| Click | Selects the outermost prefab instance under the pointer. |
| Click again at the same spot | Selects the entity itself, then each entity behind it, then the first again. |
| Shift+click | Adds to the selection. |
| Ctrl+click | Adds to or removes from the selection. |
| Click empty space | Clears the selection. |
| Drag from empty space | Selects everything visible in the rectangle. Hold Shift to add or Ctrl to remove. Escape cancels. |

You can select only what's drawn. Hidden entities and the back of a one-sided surface can't be selected, a sprite counts only where its image shows, and a tilemap only where it has a tile.

While the Scene view has focus, these keys act on the selection as they do in the Hierarchy:

| Key | Action |
| --- | --- |
| Delete (Cmd+Backspace on a Mac) | Delete |
| Ctrl+D | Duplicate |
| Ctrl+X, Ctrl+C, Ctrl+V | Cut, copy, paste |
| Ctrl+Shift+V | Paste as child |
| Ctrl+A | Select all |

See [Cut, copy and paste](hierarchy.md#cut-copy-and-paste).

## Move, rotate and scale

The handles stay the same size at any distance. X is red, Y green and Z blue.

| Tool | Drag |
| --- | --- |
| **Move** | An arrow to move along its axis, or a square to move across two axes. Hold Shift and drag the center square to move across the view. |
| **Rotate** | A circle to rotate around its axis, the outer circle to rotate around the view direction, or inside to rotate freely. |
| **Scale** | An axis to scale along it, or the center cube to scale evenly. |

With **Pivot**, each selected entity rotates and scales around itself. With **Center**, they rotate and scale around their shared center. Ctrl+Z undoes a drag, and Escape cancels it while you drag.

There's no handle on the root of a prefab you've opened on its own, or on a model's prefab.

## Snapping

Hold Ctrl while you drag a handle to snap it.

| Tool | Default step |
| --- | --- |
| Move | 0.25 meters |
| Rotate | 15 degrees |
| Scale | 0.1 |

Move snaps the **Position** of the first selected entity, in its parent's units, and the rest move with it.

With the magnet on, handles snap without Ctrl, and Ctrl lets you drag freely. To change the steps, click the arrow beside the magnet. They're saved in `settings/snapping.json` and shared with everyone on the project.

## The Rect tool

The Rect tool (T) draws a rectangle around the selection. On a sprite, the rectangle follows the sprite's X and Y axes.

| Drag | Result |
| --- | --- |
| A corner | Resizes from the opposite corner. |
| A side | Resizes in one direction. |
| Just outside a corner | Rotates around the pivot. |
| Inside the rectangle | Moves. A click selects what's under the pointer. |
| The pivot circle | Moves the pivot. On a sprite, this sets its **Pivot**. |

| Hold | Effect |
| --- | --- |
| Shift | Keeps proportions, rotates in 15-degree steps, or moves along one axis. |
| Alt | Resizes around the pivot. |
| Space | Resizes a sprite by its scale instead of its **Size**. |

The Rect tool resizes a sprite by changing its **Size**, so a 2D collider that follows the size follows too. Other entities are resized by their scale. A sprite's pivot snaps to the corners, edge midpoints and center when it's close. Moving and rotating snap like the handles. Resizing doesn't snap.

## Shape dots

Some selected components draw their shape, with dots you can drag.

| Component | The dots set |
| --- | --- |
| Point light | Range |
| Spot light | Range, with the center dot, and angle, with the four dots around it |
| Camera | Field of view, or size for an orthographic camera |
| Audio Source | Min and max distance |
| Particle Emitter | Shape values, such as radius or angle |
| Point Light 2D | Range, inner range and angle |
| Camera Bounds 2D | Width and height |

### Edit a component's shape

Some components have a button at the top of their Inspector section for editing them in the Scene view, such as **Edit Collider**, **Edit Joint**, **Edit Points**, and **Edit Link** and **Edit Volume** in the Navigation package. While the button is on, the component's dots replace the tool handles.

- Drag a dot to move it.
- Click a line between two dots to add a dot.
- Hold Ctrl and click a red dot to delete it.
- Points such as a joint's anchors get their own Move handle.

To stop, click the button again, press Escape, or choose a tool.

## Draw modes

The three buttons at the right end of the toolbar change how the Scene view draws. The Game view isn't affected.

| Mode | Description |
| --- | --- |
| **Shaded** | Draws the scene as the game does. This is the default. |
| **Wireframe** | Draws every triangle edge in white. |
| **Shaded Wireframe** | Draws faint edges over the shading. |

The wireframe modes are grayed out if your graphics card can't draw lines.

## The grid

**Grid** draws lines on the ground one unit apart, with every tenth line stronger. The spacing changes to 0.1, 10 or 100 units as you zoom. In the 2D view, the grid lies on the XY plane.

## The sky

**Sky** is on by default. It draws the game camera's [Sky](../graphics/cameras.md#sky) or [Skybox](../graphics/cameras.md#skybox) behind the scene, and lights the scene with the Skybox as the game does. With several cameras, it uses the one that draws first.

Orthographic views, including the 2D view, don't draw a Skybox, but its light still lights the scene. When **Sky** is off, the Scene view shows its clear color.

## Lighting

**Lighting** is on by default, so the Scene view uses the scene's own lights. Turn it off to light the scene with two editor lights that turn with the view. They replace directional lights, Skybox light and 2D lights, and don't cast shadows. Use it to work in a dark level. Point and spot lights still light what's near them, and 2D art is drawn unlit.

The Game view and the built game keep their lighting. See also [2D lights](../2d/lights-2d.md).

## Icons and outlines

Lights, cameras, audio sources, particle effects and camera bounds have icons. Click an icon to select its entity.

The selection has an orange outline, and its children a blue-gray one. A selected light shows its reach, and a selected camera shows what it sees.

**Bones** draws a dot at each joint of every skinned mesh. Click a bone or dot to select its joint.

When you select a Particle Emitter, an overlay in the bottom-right corner lets you play, pause, **Restart** and **Stop** it. See [Particle Emitter](../effects/particle-emitter.md).

## The 2D view

Press 2 or click **2D** to look at the XY plane from the front, with +Y up. The 2D view is orthographic and doesn't rotate.

| Action | Result |
| --- | --- |
| Right-drag, or Alt + left-drag | Pan. |
| Mouse wheel | Zoom toward the pointer. Hold Alt to zoom toward the pivot. |
| Up and Down arrows | Move the view up and down. |

Press 2 again to go back to the 3D view. A scene made from the **2D Game** template opens in the 2D view. See [Make, open and save scenes](../concepts/scenes-and-prefabs.md#make-open-and-save-scenes).

## The orientation gizmo

The gizmo in the top-right corner shows which way the view faces. The +X, +Y and +Z cones are red, green and blue. The label under it names the side you're looking from, such as **Top**, or shows **Persp** or **Iso**.

| Action | Result |
| --- | --- |
| Click a cone | View from that side. |
| Shift+click or middle-click a cone | View from that side, orthographic. |
| Click the cube or the label | Switch between perspective and orthographic. |
| Shift+click or middle-click the cube | View from slightly above, in perspective. |
| Double-click the cube | Frame the selection. |
| Right-click the gizmo | Choose **Free**, **Right**, **Top**, **Front**, **Left**, **Bottom**, **Back** or **Perspective**. |
| Click the padlock | Lock rotation, so the right button and Alt pan. |

## Drop files into the scene

Drag a file from the Project panel into the Scene view.

| File | Result |
| --- | --- |
| Prefab or model | Places an instance on the surface under the pointer, or on the ground. |
| Image, or one slice of an image | Creates a sprite under the pointer in the 2D view, or at the pivot in 3D. |
| Several images or slices | Creates a sprite that plays them as frames. See [Sprites](../2d/sprites.md). |
| Material | Assigns it to the mesh under the pointer. |

In a prefab you've opened on its own, dropped entities go under its root. See [Make a prefab and place instances](../concepts/scenes-and-prefabs.md#make-a-prefab-and-place-instances).

## Draw from your code

Your game can draw lines that appear only in the Scene view. In C#, a system in an `[EditorOnly]` plugin draws with `context.Gizmos` and reads the selection from `context.Selection`. In Rust, use Bevy's `Gizmos`. See [Plugins](../concepts/csharp.md#plugins) and [Rust in a game](../concepts/rust.md).

## In the Scripting API

- [Gizmos](../../api/abyss.core.gizmos.md) and [EditorSelection](../../api/abyss.core.editorselection.md): lines in the Scene view, and the selection.
- [Schedule.EditInScene](../../api/abyss.core.schedule.md#editinscenet), [SceneEditHandles](../../api/abyss.core.sceneedithandles.md) and [SceneEdit](../../api/abyss.core.sceneedit.md): your own dots on a component's shape.
- [World.DrawInScene](../../api/abyss.core.world.md#drawinscene) and [World.DrawInScene2D](../../api/abyss.core.world.md#drawinscene2d): triangles and lines drawn in the Scene view.

## See also

- [The Hierarchy](hierarchy.md)
- [The Inspector](inspector.md)
- [Scenes and prefabs](../concepts/scenes-and-prefabs.md)
- [The Game view](game-view.md)
