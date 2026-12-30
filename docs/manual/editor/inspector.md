# The Inspector

The Inspector shows the selected entity or file and lets you change it. Open it with **Window ▸ Inspector** (Ctrl+3). On a Mac, use Cmd in place of Ctrl.

For an entity, the Inspector shows its header, a section for each component, its material, and **Add Component**. For a file, it shows the file's kind, its address, and its import settings or contents. See [Import settings](project-panel.md#import-settings).

## Lock the Inspector

Click the padlock at the right end of the Inspector's tab to lock it. The Inspector keeps showing what it shows while you select other things. Use it to drag a file or an entity into one of its slots. Click the padlock again to unlock it.

## The entity header

| Control | Description |
| --- | --- |
| Active checkbox | Turns the entity and its children on or off. An inactive entity isn't drawn, and systems skip it. |
| Visibility eye | Shows or hides the entity. Its systems keep running. |
| Name box | Renames the entity. |
| **Debug** | Shows the component data as your code sees it. See [The Debug view](#the-debug-view). |
| **Layer** | Sets the entity's layer. See [Layer](#layer). |
| **Prefab** | Names the prefab, with **Overrides ▾** and **Open**. See [Overrides](../concepts/scenes-and-prefabs.md#overrides). |

Click the eye to switch between **Hidden** and **Inherited**. An inherited entity is drawn when its parent is drawn. Click the arrow beside the eye for **Visible**, which draws the entity even under a hidden parent. A dimmed eye means a parent hides the entity. In code, use `world.SetActive` and `world.SetVisibility`.

### Layer

**Layer** sets which of the project's 32 layers the entity is on. A camera's **Culling Mask** uses it, and so do physics and raycasts. **Add Layer...** opens **Project Settings** at **Layers**. If the entity has children, the editor asks whether to change them too. See [Layers](../scripting/layers.md).

## Component sections

Each component has a section. Click its header to fold or unfold it.

- The **?** button opens the component's page in this manual or the Scripting API. Your own components get one when they name a page. See [Declaring a component](../concepts/csharp.md#declaring-a-component).
- Right-click the header for its menu. **Edit Script** comes first for a component your scripts or a package's declare, and opens its script in your code editor at the struct. **Revert** and **Apply** follow for a component an instance added. **Reset** sets the component back to the values **Add Component** gives a new one: a transform goes back to the origin with no rotation and a scale of 1. **Remove Component** is last.

If you delete or rename the script of a component, its values are kept, grayed out, and come back once code declares the component again.

Some components have a button at the top of their section, such as **Edit Collider**, for editing their shape in the Scene view. See [Edit a component's shape](scene-view.md#edit-a-components-shape).

## Fields

Each row has the field's name on the left and its value on the right. Names are written as words, so `shadowDepthBias` shows as **Shadow Depth Bias**. Hover over a name to see its name in code and its `[Tooltip]`.

| Field type | Shown as |
| --- | --- |
| Number | A box. Drag left or right to change it, or click to type. A drag that reaches the edge of the screen goes on from the other edge, so it never runs out of room. A typed number takes effect when you press Enter or Tab, or click away. |
| Number with `[Range(min, max)]` | A slider with a number box. |
| Rotation | Three angles in degrees. |
| Enum | A list of its values. A `[Flags]` enum is a list of checkboxes. An enum is saved by its value's name, so reordering or renumbering its values keeps saved values. |
| `LayerMask` | A list of layers to tick. |
| `FixedText32` to `FixedText256`, [`SharedText`](../scripting/texts.md) | A text box. |
| [`LocalizedString`](../localization/strings.md#strings-in-components) | A slot that names a string. Click it to pick or create one. |
| `FixedList8<T>` to `FixedList128<T>`, a [list component](../scripting/lists.md) | A foldout of items. **+** adds a copy of the last item and **-** removes the last. Drag an item's handle to move it, or click its cross to remove it. |
| Your own struct | A foldout with a row per field. |
| Asset, file or entity | A slot. See [Slots](#slots). |
| Color | A swatch. See [Colors](#colors). |

### Slots

A slot is a box that names an asset, a file or an entity. An empty slot shows **None**. If what it named is gone, it shows **Missing**.

- Drag a file from the Project panel onto the slot, or an entity from the Hierarchy. A slot takes only what fits.
- Click the button at the right end to choose from a list. Type to search, and press Enter to choose.
- Click the slot to highlight its file in the Project panel, or its entity in the Hierarchy.

The **Mesh** and **Material** slots are covered in [Meshes and materials](../graphics/meshes-and-materials.md).

### Colors

Click a color swatch to open the picker. Set the color with the square and hue bar, the sliders, or a **Hexadecimal** value. For an HDR color, **Intensity** doubles the light with each step. Press Enter or click outside the picker to keep the color, or press Escape to go back to the original.

## Several entities at once

When you select several entities, the Inspector shows the sections they all have and edits them together. A value that differs shows a dash. **Add Component** adds to the entities that lack it, and **Reset** and **Remove Component** act on all of them.

## The clipboard

Right-click a row's name for **Copy** and **Paste**, or click the name and press Ctrl+C and Ctrl+V. The Inspector uses your system clipboard, so values copy as text, such as `Vector3(1,2.5,-3)` or `#80FFFF`. **Paste** sets the value on every selected entity.

## Add Component

1. Click **Add Component** at the bottom of the Inspector.
2. Type part of a component's name.
3. Press Enter to add the first match, or click any match.

A component that needs others adds them too, and Ctrl+Z removes them all.

## Undo

Each change is one undo step, from a whole drag to an added component. Ctrl+Z undoes it, and Ctrl+Y or Ctrl+Shift+Z redoes it.

## The Debug view

**Debug** shows every component under its name in code, and every field as plain values, including fields marked `[HideInInspector]`. It also shows components the Inspector can't show yet. Debug stays on until you turn it off.

## In the Scripting API

- [AbyssComponentAttribute](../../api/abyss.core.abysscomponentattribute.md): a component, and the page its **?** opens.
- [RangeAttribute](../../api/abyss.core.rangeattribute.md), [TooltipAttribute](../../api/abyss.core.tooltipattribute.md), [HideInInspectorAttribute](../../api/abyss.core.hideininspectorattribute.md) and [ColorUsageAttribute](../../api/abyss.core.colorusageattribute.md): how a field shows.
- [FixedList8&lt;T&gt;](../../api/abyss.core.fixedlist8-1.md), [EntityRef](../../api/abyss.core.entityref.md), [PrefabRef](../../api/abyss.core.prefabref.md), [AudioClipRef](../../api/abyss.core.audioclipref.md), [SceneRef](../../api/abyss.core.sceneref.md), [FileRef](../../api/abyss.core.fileref.md), [FileKindAttribute](../../api/abyss.core.filekindattribute.md) and [LayerMask](../../api/abyss.core.layermask.md): lists, slots and layers.
- [World.SetActive](../../api/abyss.core.world.md#setactive), [World.SetVisibility](../../api/abyss.core.world.md#setvisibility) and [EntityVisibility](../../api/abyss.core.entityvisibility.md): the active checkbox and the eye.
- [Schedule.NoteInEditor](../../api/abyss.core.schedule.md#noteineditort) and [Schedule.ComponentMenu](../../api/abyss.core.schedule.md#componentmenut): a line under a component, and an item in its header menu.
- [SystemClipboard](../../api/abyss.core.systemclipboard.md): the clipboard.

## See also

- [The Hierarchy](hierarchy.md)
- [Declaring a component](../concepts/csharp.md#declaring-a-component)
- [Scenes and prefabs](../concepts/scenes-and-prefabs.md)
