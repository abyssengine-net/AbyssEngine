# The Hierarchy

The Hierarchy lists the entities in the open scene as a tree, with each entity under its parent. Open it with **Window ▸ Hierarchy** (Ctrl+4). On a Mac, use Cmd in place of Ctrl.

## The panel

The bar along the top holds **+** to create an entity, the search box, the arrows that unfold every entity (**Expand all**) and fold every entity (**Collapse all**), and **Engine**, which also lists the engine's own entities.

Each scene's entities sit under a band with the scene's name. A `*` after the name means the scene has unsaved changes. Right-click the band for **Save Scene**, **Save Scene As...**, **Show in Project** and, while the game plays, **Unload Scene**. Entities in no scene are listed last, under **Outside Scenes**.

Each row is an entity. A teal row is a prefab instance or a part of one (see [Prefabs](../concepts/scenes-and-prefabs.md#prefabs)). A faded row is inactive, cut, or one of the engine's own. Double-click a row to frame the entity in the Scene view.

## Select entities

Click a row to select it. The Inspector shows the entity you selected last.

| Action | Result |
| --- | --- |
| Ctrl+click | Adds to or removes from the selection. |
| Shift+click | Selects every row between it and the one you clicked last. |
| Ctrl+A | Selects every row shown. |
| Up, Down | Selects the row above or below. |
| Left, Right | Folds or unfolds the row. |

Drag, cut, copy, paste, duplicate and delete act on the whole selection, and children go with their parents. Ctrl+Z undoes each action.

## Make entities

1. Click **+** or right-click empty space to create the entity at the top of the scene. To create it as a row's last child, right-click that row.
2. Choose what to create.

| Item | Creates |
| --- | --- |
| **Create Empty** | An entity with a Transform (Ctrl+Shift+N). |
| **3D Object** | A cube, sphere, capsule, cylinder, plane or quad. |
| **2D Object** | A sprite, a shape or a tilemap. See [Sprites](../2d/sprites.md) and [Tilemaps](../2d/tilemaps.md). |
| **Light** | A 3D or 2D light. See [Lights](../graphics/lights.md) and [2D lights](../2d/lights-2d.md). |
| **Audio** | An Audio Source. See [Audio sources](../audio/sources.md). |
| **Effects** | A particle emitter, trail, line or force field. See [Particle Emitter](../effects/particle-emitter.md). |
| **UI** | A UI Document or a UI Panel. See [UI documents](../ui/documents.md). |
| **Camera** | A camera, a 2D camera, Camera Bounds 2D, a First Person Shot or a Third Person Shot. See [Cameras](../graphics/cameras.md) and [Camera shots](../graphics/camera-shots.md). |

An entity made at the top of the scene goes to the middle of the **Scene** view, at the point the view orbits around. In the 2D view its Z is 0. A child goes where its parent is.

Items your code and packages add come after these. See [Plugins](../concepts/csharp.md#plugins). The same items are in the **Entity** menu.

## Rename, copy and delete

These commands are in a row's menu.

| Command | Shortcut | Description |
| --- | --- | --- |
| **Rename** | F2 (Enter on a Mac) | Type the name and press Enter, or press Escape to cancel. |
| **Duplicate** | Ctrl+D | Copies the selection right after itself, so **Cube** becomes **Cube (1)**. |
| **Delete** | Delete (Cmd+Backspace on a Mac) | Deletes the selection and its children. |
| **Cut** | Ctrl+X | Marks the selection to move with the next paste. Escape cancels. |
| **Copy** | Ctrl+C | Copies the selection and its children. |
| **Paste** | Ctrl+V | Pastes after the selected entity's siblings, or at the top if nothing is selected. |
| **Paste Special ▸ Paste as Child (Keep Local Transform)** | Ctrl+Shift+V | Pastes under the selected entity. **Keep World Transform** keeps the world position instead. |

A copy of a prefab instance is another instance of the same prefab. You can't delete parts a prefab put in an instance.

A row's menu also has **Prefab ▸ Unpack** (see [Nested instances and unpacking](../concepts/scenes-and-prefabs.md#nested-instances-and-unpacking)) and the commands to [line up with the view](scene-view.md#line-up-with-the-view).

## Arrange by dragging

Drag a row to change its parent or its place:

- Drop it on the middle of a row to make it that row's last child.
- Drop it on the top or bottom edge of a row to put it beside that row.
- Drop it below every row to put it last at the top of the scene.

Entities keep their world position. You can't drag parts of a prefab instance, but you can add other entities inside one.

Drag rows onto a folder in the Project panel to make prefabs of them. See [Make a prefab and place instances](../concepts/scenes-and-prefabs.md#make-a-prefab-and-place-instances).

## Drop files from the Project panel

Drag a file onto a row to create an entity under it, or below the rows to create it at the top.

| File | Creates |
| --- | --- |
| Prefab or model | An instance. |
| Image, or one slice of an image | A sprite. |
| Several images or slices | A sprite that plays them as frames, with an Animator. See [Sprites](../2d/sprites.md). |
| Material, onto a row | Assigns the material to that entity. |

## Search

Type in the search box to list only the entities that match. Every word must match, and case doesn't matter.

| Search | Finds |
| --- | --- |
| `cube` | Entities with "cube" in their name. |
| `#412` | Entity 412. |
| `t:spin` | Entities with a component that has "spin" in its name. |
| `t=Transform` | Entities with exactly that component. |

Press **Enter** to select the first entity that matches. The search stays, so the other matches stay listed.

Click the **x** at the end of the search box to show the whole tree again.

## A prefab open on its own

When you open a prefab on its own, the Hierarchy lists only its entities. Click **‹** at the top to go back to the scene. See [Edit a prefab on its own](../concepts/scenes-and-prefabs.md#edit-a-prefab-on-its-own).

## In the Scripting API

- [Schedule.EntityMenu](../../api/abyss.core.schedule.md#entitymenu): your own items in the **Entity** menu and the Hierarchy's menu.
- [EditorSelection](../../api/abyss.core.editorselection.md): the editor's selection, read from a system.

## See also

- [The Inspector](inspector.md)
- [The Scene view](scene-view.md)
- [Scenes and prefabs](../concepts/scenes-and-prefabs.md)
