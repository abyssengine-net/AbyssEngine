# The Inspector

The Inspector shows the selected entity or file and lets you change it. Open it with **Window ▸ Inspector** (Ctrl+3).

On a Mac, use Cmd in place of Ctrl for every shortcut on this page.

## What it shows

| Selection | The Inspector shows |
| --- | --- |
| Nothing | **Nothing selected.** |
| An entity | Its header, a section for each component, its material, and **Add Component**. |
| Several entities | The components they share. See [Several entities at once](#several-entities-at-once). |
| A file | Its kind, its address, and its import settings or contents. See [Import settings](project-panel.md#import-settings). |
| Several files | Shared import settings for several images or models, or a count by kind. See [Several files at once](project-panel.md#several-files-at-once). |

## Lock the Inspector

Click the padlock at the right end of the Inspector's tab to lock it. While it's locked, the Inspector keeps showing what it shows, and you can select other things. Use it to drag a file from the Project panel, or an entity from the Hierarchy, into a slot of what the Inspector shows.

Click the padlock again to unlock it. The Inspector then shows what you selected last. If the entity it shows is deleted, it unlocks.

## The entity header

The first line holds the active checkbox, the visibility eye, the name box and **Debug**. Under it are the **Layer** row and, for an entity in a prefab instance, the **Prefab** row.

| Control | Description |
| --- | --- |
| Active checkbox | Turns the entity and its children on or off. An inactive entity isn't drawn, and systems skip it. |
| Visibility eye | Shows or hides the entity. Its systems keep running. |
| Name box | Renames the entity. An entity with no name shows its number, such as `#12`. |
| **Debug** | Shows the component data as your code sees it. See [The Debug view](#the-debug-view). |
| **Layer** | Sets the entity's layer. See [Layer](#layer). |
| **Prefab** | Names the prefab, with **Overrides ▾** and **Open**. See [Overrides](../concepts/scenes-and-prefabs.md#overrides). |

When a parent is inactive, the Inspector shows **Switched off by something above it.** under the header.

### The visibility eye

The eye shows the entity's `Visibility`:

| Eye | Visibility | Description |
| --- | --- | --- |
| Plain | **Inherited** | Drawn when its parent is drawn. New entities start here. |
| Struck through | **Hidden** | Not drawn, and neither are children set to Inherited. |
| Accent color | **Visible** | Drawn even under a hidden parent. |
| Dimmed | Inherited | Hidden by a parent, which the header names, such as **Hidden by Door above it.** |

Click the eye to switch between **Hidden** and **Inherited**. To choose any of the three, click the arrow beside it or right-click it.

In code, use `world.SetActive` and `world.SetVisibility`, and read visibility with `world.VisibilityOf` and `world.HiddenBy`.

### Layer

**Layer** sets which of the project's 32 layers the entity is on. A camera's **Culling Mask** uses it, and so do physics and raycasts. The list shows each layer as number and name, such as **8: Player**. **Add Layer...** opens **Project Settings** at **Layers**.

If the entity has children, the editor asks whether to change them too: **Yes, Change Children**, **No, This Entity Only** or **Cancel**. See [Layers](../scripting/layers.md).

## Component sections

Each component has a section. Click its header to fold or unfold it. The Transform comes first.

- The header shows the component's name as words, so `DirectionalLight` is **Directional Light**. Your own components show their namespace at the right. Hover over the header to see the name in code.
- The **?** button opens the component's page in this manual or the Scripting API. Your own components get one when they name a page. See [Declaring a component](../concepts/csharp.md#declaring-a-component).
- Right-click the header for **Remove Component**. It's grayed out when another component needs this one. For a component an instance added, the menu also has **Revert** and **Apply**. Items added with `schedule.ComponentMenu` come last.

Some sections hold more than one component. **Mesh 3D**, for example, holds the mesh and its shadow settings.

A line with an info icon at the top of a section explains what the component will do, such as a collider on a moving body using its mesh's hull. Editor code adds these lines with `schedule.NoteInEditor`.

If you delete or rename the script of a component, its section shows **No code declares Wobble any more.** Its values are kept, grayed out, and come back once code declares the component again.

Components the Inspector can't show yet are listed at the bottom, such as **2 components are not shown here yet**. The Debug view shows them.

Some components have a button at the top of their section, such as **Edit Collider**, for editing their shape in the Scene view. See [Edit a component's shape](scene-view.md#edit-a-components-shape).

## Fields

Each row has the field's name on the left and its value on the right. Names are written as words:

| In code | In the Inspector |
| --- | --- |
| `shadowDepthBias`, `shadow_depth_bias` | **Shadow Depth Bias** |
| `m_Speed`, `_speed` | **Speed** |
| `fov` | **FOV** |
| `HDRColor` | **HDR Color** |
| `item1` | **Item 1** |
| `size2D` | **Size 2D** |

Enum values are written as words too. Hover over a name to see its name in code and its `[Tooltip]`.

| Field type | Shown as |
| --- | --- |
| Number | A box. Drag left or right to change it, or click to type. Hold Shift to drag ten times faster, or Alt for a hundred times slower. |
| Number with `[Range(min, max)]` | A slider with a number box. |
| Vector | A box for each of **X**, **Y**, **Z** and **W**. |
| Rotation | Three angles in degrees, applied in the order Z, X, Y. The angle you type is kept, so 190 stays 190. |
| `bool` | A checkbox. |
| Enum | A list of its values. |
| `[Flags]` enum | A list of checkboxes, with **Nothing** and **Everything**. |
| Rust enum with values | A list, with the chosen variant's fields under it. |
| `LayerMask` | A list of layers to tick. |
| `FixedText32` to `FixedText256` | A text box, limited to the field's size. |
| [`SharedText`](../scripting/texts.md) | A text box with room for 16,384 bytes. |
| [`LocalizedString`](../localization/strings.md#strings-in-components) | A slot that names a string, such as `Menu ▸ Play`. Click it to pick or create one. |
| `FixedList8<T>` to `FixedList128<T>` | A foldout with a size and **Element 0**, **Element 1** and so on. **+** adds a copy of the last item and **-** removes the last. |
| [List component](../scripting/lists.md) | The same, as **Items**, with no size limit. |
| Your own struct | A foldout with a row per field. A struct of two to four numbers named like axes, such as `x`, `y`, `z` or `min`, `max`, is one row. |
| Asset, file or entity | A slot. See [Slots](#slots). |
| Color | A swatch. See [Colors](#colors). |

### Slots

A slot is a box that names an asset, a file or an entity. An empty slot shows **None**, such as **None (Prefab)**. If what it named is gone, it shows **Missing (Prefab)** in the warning color.

- Drag a file from the Project panel onto the slot, or an entity from the Hierarchy. A slot takes only what fits, so a `FileRef` with `[FileKind(".abynav")]` takes only `.abynav` files.
- Click the button at the right end to choose from a list, such as the project's files of that kind, the built-in meshes or a model's bones. See [The slot's list](#the-slots-list).
- Click the slot to highlight its file in the Project panel, or its entity in the Hierarchy. Double-click it to select the file.

The **Mesh** and **Material** slots are covered in [Meshes and materials](../graphics/meshes-and-materials.md). The material's values are shown at the bottom of the Inspector.

### The slot's list

The list shows **None**, then each choice with its folder. What the slot holds has a check mark.

Type to search. A choice matches when its name or folder contains every word you type.

| Key | Action |
| --- | --- |
| Up, Down | Move. |
| Page Up, Page Down | Move a page. |
| Enter | Choose. |
| Esc | Close without choosing. |
| Right, Left | Open or fold a bone or entity in a tree. |

A model's bones and the scene's entities show as a tree. A prefix every bone shares, such as `mixamorig:`, is dimmed.

### Colors

A color shows as a swatch, with its alpha as a bar along the bottom. An HDR color, which can be brighter than white, shows **HDR**. Click the swatch to open the picker:

- The original color sits beside the new one. Click it to go back.
- Set the color with the square and hue bar, or with sliders for **RGB 0-255**, **RGB 0-1.0** or **HSV**.
- Type a **Hexadecimal** value, with six digits or eight with alpha.
- For an HDR color, **Intensity** doubles the light with each step.

Press Enter or click outside the picker to keep the color. Press Escape to go back to the original. A `Vector3` or `Vector4` field with `[ColorUsage]` shows as a color.

## Several entities at once

When you select several entities, the Inspector shows the sections they all have and edits them together.

- A value that differs shows a dash.
- An edit applies to each entity. Typing one angle of a rotation changes only that angle on each.
- **Add Component** lists the components not all of them have, and adds to those that lack it. **Remove Component** removes it from all of them.
- A component only some of them have is named at the bottom, such as **Light is on only some of them, so it is not shown.**

## The clipboard

The Inspector uses your system clipboard, so you can paste values into other programs and back.

- Right-click a row's name for **Copy** and **Paste**. Right-click a number box to copy just that number.
- A rotation also has **Copy Euler Angles** and **Copy Quaternion**.
- Click a row's name, then use Ctrl+C and Ctrl+V.

| Value | Copied as |
| --- | --- |
| Number | `0.1`, `-3` |
| Checkbox | `True`, `False` |
| Vector | `Vector3(1,2.5,-3)` |
| Rotation | `Quaternion(x,y,z,w)`, or its angles as a `Vector3` |
| Color | `#80FFFF`, with two more digits for alpha below 1. An HDR color copies as `Color(r,g,b,a)`. |
| Rust enum variant | `Enum:Hidden` |

**Paste** sets the value on every selected entity. It's grayed out when the clipboard holds nothing that fits. Hover over it to see why. A color pastes from `#RGB`, `#RRGGBB`, `#RRGGBBAA` or `Color(r,g,b,a)`.

Your code can use the same clipboard with `SystemClipboard.Text`.

## Add Component

Click **Add Component** at the bottom of the Inspector and type part of a component's name. Press Enter to add the first match, or click any match. Components the entity already has aren't listed.

A component that needs others adds them too, and Ctrl+Z removes them all. Fields start at the values your code declares them with.

## Undo

Each change is one undo step, from a whole drag to an added component. Ctrl+Z undoes it, and Ctrl+Y or Ctrl+Shift+Z redoes it. The **Edit** menu names the step, such as **Undo Transform.translation.x**.

## The Debug view

**Debug** shows every component under its name in code, and every field as plain values, including fields marked `[HideInInspector]`. Values that Bevy computes, such as `GlobalTransform`, are grayed out. Debug stays on until you turn it off, even after you restart the editor.

## Notes

- An enum field is saved as its value's number.

## In the Scripting API

- [AbyssComponentAttribute](../../api/abyss.core.abysscomponentattribute.md): a component, and the page its **?** opens.
- [RangeAttribute](../../api/abyss.core.rangeattribute.md), [TooltipAttribute](../../api/abyss.core.tooltipattribute.md), [HideInInspectorAttribute](../../api/abyss.core.hideininspectorattribute.md) and [ColorUsageAttribute](../../api/abyss.core.colorusageattribute.md): how a field shows.
- [FixedList8&lt;T&gt;](../../api/abyss.core.fixedlist8-1.md), [EntityRef](../../api/abyss.core.entityref.md), [PrefabRef](../../api/abyss.core.prefabref.md), [FileRef](../../api/abyss.core.fileref.md), [FileKindAttribute](../../api/abyss.core.filekindattribute.md) and [LayerMask](../../api/abyss.core.layermask.md): lists, slots and layers.
- [World.SetActive](../../api/abyss.core.world.md#setactive), [World.SetVisibility](../../api/abyss.core.world.md#setvisibility) and [EntityVisibility](../../api/abyss.core.entityvisibility.md): the active checkbox and the eye.
- [Schedule.NoteInEditor](../../api/abyss.core.schedule.md#noteineditort) and [Schedule.ComponentMenu](../../api/abyss.core.schedule.md#componentmenut): a line under a component, and an item in its header menu.
- [SystemClipboard](../../api/abyss.core.systemclipboard.md): the clipboard.

## See also

- [The Hierarchy](hierarchy.md)
- [Declaring a component](../concepts/csharp.md#declaring-a-component)
- [Scenes and prefabs](../concepts/scenes-and-prefabs.md)
