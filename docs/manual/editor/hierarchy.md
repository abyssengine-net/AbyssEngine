# The Hierarchy

The Hierarchy lists the entities in the open scene as a tree, with each entity under its parent. Open it with **Window ▸ Hierarchy** (Ctrl+4).

On a Mac, use Cmd in place of Ctrl for every shortcut on this page. See [On a Mac](../getting-started/editor.md#on-a-mac).

## The panel

The bar along the top holds:

| Control | Description |
| --- | --- |
| **+** | Creates an entity at the top of the scene. See [Make entities](#make-entities). |
| Search box | Finds entities by name or component. See [Search](#search). |
| **Expand**, **Collapse** | Opens or closes every row. |
| **Clear** | Clears the search. |
| **Engine** | Also lists the engine's own entities, such as one for each system and resource. |

A count at the right shows how many entities are listed, such as `406 of 580 entities`.

## Scenes

Each scene's entities sit under a band with the scene's name. A `*` after the name means the scene has unsaved changes. Click the band to fold or unfold it. Click **⋮** at its right end, or right-click it, for its menu:

| Item | Description |
| --- | --- |
| **Save Scene** (Ctrl+S) | Saves the scene. |
| **Save Scene As...** (Ctrl+Shift+S) | Saves the scene to a new file. |
| **Show in Project** | Selects the scene file in the Project panel. |
| **Unload Scene** | Unloads a scene the game loaded. Only while the game plays. |

You can't save while the game plays. While a scene loads, its band shows its progress, such as `Loading 45%`, or `Ready · held` for a scene held until the game shows it. See [Load scenes while the game plays](../concepts/scenes-and-prefabs.md#load-scenes-while-the-game-plays).

Entities in no scene are listed last, under **Outside Scenes**. While the game plays, right-click empty space and choose **Show the Game's Interface** to list the UI documents the game shows.

## Rows

Each row is an entity. An entity with no name shows its number, such as `#412`. Click a row's arrow to fold or unfold it, or Alt+click to fold or unfold everything under it.

| Row | Meaning |
| --- | --- |
| Teal | A prefab instance, or a part of one. Entities you add inside an instance keep the plain color. See [Prefabs](../concepts/scenes-and-prefabs.md#prefabs). |
| Faded | Inactive, cut, or one of the engine's own. |

Hiding an entity with the eye in the Inspector doesn't change its row. Double-click a row to frame the entity in the Scene view.

## Select entities

Click a row to select it. The Inspector shows the entity you selected last.

| Action | Result |
| --- | --- |
| Ctrl+click | Adds to or removes from the selection. |
| Shift+click | Selects every row between it and the one you clicked last. |
| Ctrl+A | Selects every row shown. |
| Click empty space | Clears the selection. |
| Right-click a row | Selects it and opens its menu. On a selected row, the selection stays. |

Drag, cut, copy, paste, duplicate and delete act on the whole selection, and children go with their parents. Ctrl+Z undoes each action. When you select an entity in the Scene view, the Hierarchy scrolls to it.

### Keys

While the Hierarchy has focus:

| Key | Action |
| --- | --- |
| Up, Down | Select the row above or below. |
| Home, End | Select the first or last row. |
| Page Up, Page Down | Move a page. |
| Shift or Ctrl with any of these | Select every row on the way. |
| Left | Fold the row, or go to its parent. |
| Right | Unfold the row, or go to the next row with children. |
| Alt+Left, Alt+Right | Fold or unfold everything under the row. |
| F2 (Enter on a Mac) | Rename. |
| Ctrl+D | Duplicate. |
| Delete (Cmd+Backspace on a Mac) | Delete. |
| Ctrl+X, Ctrl+C, Ctrl+V | Cut, copy, paste. |
| Ctrl+Shift+V | Paste as child. |
| Escape | Cancel a cut. |

In the search box, press Up or Down to move to the rows.

## Make entities

To create an entity, do one of these:

- Click **+**, or right-click empty space, to create it at the top of the scene.
- Right-click a row to create it as that row's last child.
- Use the **Entity** menu.

| Item | Creates |
| --- | --- |
| **Create Empty** | An entity named **Entity** with a Transform. |
| **3D Object** | **Cube**, **Sphere**, **Capsule**, **Cylinder**, **Plane** or **Quad**, with a white material. The cube, sphere and quad are 1 unit across. The capsule and cylinder are 1 unit across and 2 high. The plane is 10 units square. |
| **2D Object** | **Sprite**, **Square**, **Circle**, **Capsule**, **Triangle**, **Hexagon** and **Tilemap**. See [Sprites](../2d/sprites.md) and [Tilemaps](../2d/tilemaps.md). |
| **Light** | **Directional Light**, **Point Light**, **Spot Light**, **Point Light 2D**, **Spot Light 2D** and **Global Light 2D**. See [Lights](../graphics/lights.md) and [2D lights](../2d/lights-2d.md). |
| **Audio** | **Audio Source**. See [Audio sources](../audio/sources.md). |
| **Effects** | **Particle Emitter**, **Particle Emitter 2D**, **Particle Plane**, **Particle Force Field**, **Trail**, **Trail 2D**, **Line** and **Line 2D**. See [Particle Emitter](../effects/particle-emitter.md), [Trail](../effects/trail.md), [Line](../effects/line.md) and [Force Field](../effects/force-field.md). |
| **UI** | **UI Document** and **UI Panel**. See [UI documents](../ui/documents.md). |
| **Camera** | **Camera**, **Camera 2D** and **Camera Bounds 2D**. See [Cameras](../graphics/cameras.md). |

Items your code and packages add come after these. See [Plugins](../concepts/csharp.md#plugins).

| Shortcut | Action |
| --- | --- |
| Ctrl+Shift+N | Create an empty entity at the top of the scene. |
| Alt+Shift+N | **Create Empty Child** under the entity you selected last. |

A new entity goes at its parent's position, or at the origin. A new directional light shines down at a slant and casts shadows, and a new spot light points down. If a sibling has the same name, a number is added, such as **Point Light (1)**. The new entity is selected with its name ready to type over.

## Rename

Press F2, or choose **Rename** in a row's menu. Type the name and press Enter, or press Escape to cancel. If you clear the name, the row shows the entity's number. You can also rename an entity in the [Inspector](inspector.md#the-entity-header).

## Duplicate

Press Ctrl+D, or choose **Duplicate**, to copy the selection with its children and values. Each copy goes right after its original with a number added, so **Cube** becomes **Cube (1)**. References between the copied entities point to the copies. A copy of a prefab instance is another instance of the same prefab.

## Delete

Press Delete, or choose **Delete**, to delete the selection and its children. Ctrl+Z brings it all back.

You can't delete the engine's own entities, or parts a prefab put in an instance.

## Cut, copy and paste

| Command | Shortcut | Description |
| --- | --- | --- |
| **Cut** | Ctrl+X | Marks the selection to move with the next paste. Escape cancels. |
| **Copy** | Ctrl+C | Copies the selection and its children. You can paste it many times. |
| **Paste** | Ctrl+V | Pastes after the selected entity's siblings, or at the top if nothing is selected. |
| **Paste Special ▸ Paste as Child (Keep Local Transform)** | Ctrl+Shift+V | Pastes under the selected entity, keeping the local transform. |
| **Paste Special ▸ Paste as Child (Keep World Transform)** | | Pastes under the selected entity, keeping the world position. |

Pasted next to an entity, a copy keeps its local transform. Pasted at the top, it keeps its world position. A number is added to its name if a sibling has the same name.

The Hierarchy doesn't use your system clipboard. The Inspector does. See [The clipboard](inspector.md#the-clipboard).

A row's menu also has **Select All**, the items that make entities, **Prefab** with **Open Prefab**, **Unpack** and **Unpack Completely** (see [Nested instances and unpacking](../concepts/scenes-and-prefabs.md#nested-instances-and-unpacking)), and **Move to View**, **Align with View** and **Align View to Selected** (see [Line up with the view](scene-view.md#line-up-with-the-view)). Hover over a grayed-out item to see why.

## Arrange by dragging

Drag a row to change its parent or its place:

- Drop it on the middle of a row to make it that row's last child.
- Drop it on the top or bottom edge of a row to put it beside that row.
- Drop it below every row to put it last at the top of the scene.

If you start the drag on a selected row, the whole selection moves. Entities keep their world position.

You can't drag rows while you search, into another scene, under their own children, or when they're parts of a prefab instance or the engine's own. You can add other entities inside a prefab instance.

Drag rows onto a folder in the Project panel to make prefabs of them. See [Make a prefab and place instances](../concepts/scenes-and-prefabs.md#make-a-prefab-and-place-instances). You can also drag a row onto an entity slot in the Inspector.

## Drop files from the Project panel

Drag a file onto a row to create an entity under it, or below the rows to create it at the top.

| File | Creates |
| --- | --- |
| Prefab or model | An instance, named after the file. |
| Image, or one slice of an image | A sprite, named after the file or slice. |
| Several images or slices | A sprite that plays them as frames, with an Animator. A clip and a controller are created beside the first image. See [Sprites](../2d/sprites.md). |
| Material, onto a row | Assigns the material to that entity. |

## Search

Type in the search box to list only the entities that match. Every word must match, and case doesn't matter. The parents of each match are listed too, faded.

| Search | Finds |
| --- | --- |
| `cube` | Entities with "cube" in their name. |
| `#412` | Entity 412. |
| `t:spin` | Entities with a component that has "spin" in its name. |
| `t=Transform` | Entities with exactly that component. |
| `t:spin cube` | Entities that match both. |

`type:` and `type=` work like `t:` and `t=`. `t=Wobble` finds your component `MyGame.Wobble` with or without the namespace.

While you search, you can't drag rows, and the selection stays even if it isn't listed. Click **Clear** to show the whole tree again.

## A prefab open on its own

When you open a prefab on its own, the Hierarchy lists only its entities. Click **‹** and the scene's name at the top to go back to the scene. New and dropped entities go under the prefab's root. A model's prefab is **read-only**. See [Edit a prefab on its own](../concepts/scenes-and-prefabs.md#edit-a-prefab-on-its-own).

## In the Scripting API

- [Schedule.EntityMenu](../../api/abyss.core.schedule.md#entitymenu): your own items in the **Entity** menu and the Hierarchy's menu.
- [EditorSelection](../../api/abyss.core.editorselection.md): the editor's selection, read from a system.

## See also

- [The Inspector](inspector.md)
- [The Scene view](scene-view.md)
- [Scenes and prefabs](../concepts/scenes-and-prefabs.md)
