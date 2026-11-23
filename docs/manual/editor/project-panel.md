# The Project panel

The Project panel shows your project's files, with a folder tree on the left and the open folder's contents on the right. Open it with **Window ▸ Project** (Ctrl+5).

On a Mac, use Cmd in place of Ctrl for every shortcut on this page.

## The panel

Click a folder in the tree to open it. The bar along the top holds **+** (see [Make files](#make-files)), the path of the open folder, and the search box (see [Search](#search)). Click a folder in the path to go back up to it.

The line along the bottom describes the selected file and has an **Open** button. The **Size** slider sets the tile size. Drag it all the way left to show a list.

## The top folders

| Folder | Contents |
| --- | --- |
| `assets` | Scenes, prefabs, images, models, sounds, materials, UI documents and other assets. See [The assets folder](../concepts/assets.md#the-assets-folder). |
| `shaders` | Your shaders, in WESL. |
| `scripts` | Your C# code. See [C# in a game](../concepts/csharp.md). |
| `rust` | Your Rust code. Shown once it has a file. See [Rust in a game](../concepts/rust.md). |
| `web` | Scripts for a web build's page. Shown when the folder exists. See [JavaScript in a web game](../web/javascript.md). |

The panel hides the `.abyss` sidecar file beside each asset, and other folders such as `settings` and `cache`. See [Sidecars and identities](../concepts/assets.md#sidecars-and-identities). Files the editor doesn't use are shown faded.

## Files

Files show without their extension, so `pyramid.gltf` shows as `pyramid`. Hover over a file to see its path and kind.

A spinning ring on a tile means the file is being imported.

Sliced images and models have an arrow on their tile. Click it to show the slices, or the model's meshes, materials, clips and **Skeleton**. You can drag each of these like a file. See [Sprites](../2d/sprites.md) and [Models](../graphics/models.md).

In a Git repository, a mark on a tile shows a change since the last commit. A pencil means changed, a plus new, a minus deleted, an arrow renamed and an exclamation mark in conflict. A dot on a folder means something inside it changed. To undo changes, right-click and choose **Discard Changes…**. See [Version Control](version-control.md).

## Select files

Click a file or folder to select it and show it in the Inspector.

| Action | Result |
| --- | --- |
| Ctrl+click | Adds to or removes from the selection. |
| Shift+click | Selects everything between it and the one you clicked last. |
| Ctrl+A | Selects everything shown. |
| Click empty space | Clears the selection. |
| Drag from empty space | Selects everything the rectangle touches. Hold Shift to add, or Ctrl to toggle. Escape cancels. |
| Right-click | Selects the file and opens its menu. On a selected file, the selection stays. |

Drag, duplicate, copy, cut, paste and delete act on the whole selection. Rename works on one file at a time.

## Lock the panel

Click the padlock at the right end of the panel's tab to lock it. While it's locked, the panel stays in the folder it shows:

- Clicking a slot in the Inspector highlights the file only if it's in that folder.
- Double-clicking a slot selects the file without opening its folder.
- A script you make from another panel doesn't open its folder.

Click the padlock again to unlock the panel. **Show in Project** opens the file's folder whether the panel is locked or not.

## Open files

Double-click a file, or select it and click **Open**.

| File | Opens |
| --- | --- |
| Folder | In the panel. |
| Scene | In place of the open scene. The editor asks about unsaved changes first. |
| Prefab | On its own, for editing. See [Edit a prefab on its own](../concepts/scenes-and-prefabs.md#edit-a-prefab-on-its-own). |
| Model | Its prefab on its own, for viewing. |
| UI document | On its own, for editing. See [UI documents](../ui/documents.md). |
| Animator controller | In the **Animator** panel. |
| Animation clip | In the **Animation** window. See [Animation clips](../animation/clips.md). |
| Slice | In the **Sprite Editor**, at that slice. |
| Script, shader, style sheet, Rust file, image, sound or text | In the program your computer uses for that file type. |

Scenes, prefabs and models don't open while the game plays.

## Make files

Click **+**, or right-click and choose **New**, to create a file in the open folder. To create it in another folder, right-click that folder in the tree.

| Item | Creates |
| --- | --- |
| **Folder** | `New Folder` |
| **Component Script** | `NewComponent.cs`, in `scripts`. See [New scripts](#new-scripts). |
| **Lit Shader**, **Unlit Shader**, **UI Shader** | `NewLitShader.wesl`, `NewUnlitShader.wesl` or `NewUiShader.wesl`, in `shaders`. |
| **Scene** | `NewScene.scene`, with a Main Camera and a Directional Light. |
| **Material** | `NewMaterial.mat`, plain white. |
| **Animator Controller** | `NewController.controller`, with one layer and no states. |
| **Animation Clip** | `NewAnimation.anim`, empty and looping, at 12 frames per second. |
| **UI Document** | `NewUIDocument.ui`, with a style sheet of the same name. |
| **Style Sheet** | `NewStyleSheet.css` |
| Data assets | One item for each kind your code and packages declare, in submenus such as **Physics 2D ▸ Physics Material 2D**. See [Data assets declared in code](../concepts/csharp.md#data-assets-declared-in-code). |
| **Web Script** | `NewWebScript.js`, in `web`. |
| **Rust Crate** | `rust/Cargo.toml` and `rust/src/lib.rs`, with one plugin named after the game. See [Rust in a game](../concepts/rust.md). |

Assets go under `assets`, scripts under `scripts` and shaders under `shaders`. In other folders, the item is grayed out. If the name is taken, a number is added, such as `NewScene1.scene`. The new file is selected with its name ready to type over.

### New scripts

**Component Script** creates `NewComponent.cs`. Type a name, such as `Health`, and both the file and the component are named `Health`:

```csharp
using System.Runtime.InteropServices;
using Abyss.Core;

namespace MyGame;

/// <summary>A component of the game's own, which an entity can carry.</summary>
/// <remarks>
/// Each field is shown in the inspector and kept in a scene, and a system a plugin adds reads
/// and writes it while the game plays.
/// </remarks>
[AbyssComponent]
[StructLayout(LayoutKind.Sequential)]
public partial struct Health
{
    /// <summary>A number it holds.</summary>
    public float Value;
}
```

The namespace is your game's, or the package's when you create the script in a package. The editor builds your scripts, and the new component appears in **Add Component**. See [Declaring a component](../concepts/csharp.md#declaring-a-component).

## Rename

Press F2 (Enter on a Mac), or choose **Rename**. Type the new name and press Enter, or press Escape to cancel. The extension stays unless you type a new one. The sidecar is renamed too, so scenes and references still find the file.

You can't rename the top folders or a model's parts. Rename slices in the Sprite Editor.

**Renaming a script renames its component.** If the file declares one component with the same name, renaming `Wobble.cs` to `Bob.cs` renames the struct in your C# and in every scene and prefab that uses it. Values are kept. A component with `[AbyssComponent(Name = ...)]` keeps that name in scenes.

## Move

Drag files and folders onto a folder in the contents, the tree or the path bar. Sidecars move with their files. You can't move files between top folders, or between the project and a package. The open scene follows its file, so Ctrl+S saves it in the new place.

## Duplicate, copy and paste

| Command | Shortcut | Description |
| --- | --- | --- |
| **Duplicate** | Ctrl+D | Copies the selection beside itself with a number added, such as `pyramid 1.gltf`. |
| **Copy** | Ctrl+C | Copies the selection. You can paste it many times. |
| **Cut** | Ctrl+X | Marks the selection to move with the next paste. |
| **Paste** | Ctrl+V | Pastes into the open folder. |

Escape clears what you copied or cut. The Project panel doesn't use your system clipboard.

Each copy is a new asset with its own ID and the original's import settings. Scenes that use the original keep using it. A copy isn't addressable until you tick it. See [Moving, renaming and copying](../concepts/assets.md#moving-renaming-and-copying).

A copy of `Drift.cs` is `Drift1.cs` and declares a component named `Drift1`.

## Delete

Press Delete (Cmd+Backspace on a Mac), or choose **Delete**. Click **Delete** (Enter) to move the selection and its sidecars to the Recycle Bin, or to the Trash on macOS and Linux. Click **Cancel** (Escape) to keep it.

Ctrl+Z doesn't undo moves, renames, copies or deletes. To get a deleted file back, restore it from the Recycle Bin or Trash. It keeps its ID.

## Bring files in from your computer

Drag files or folders from your file manager onto the editor to copy them into the open folder. The Project panel shows where they'll go. The editor imports what it can read.

## Drag files out of the panel

| Drop onto | Result |
| --- | --- |
| The Hierarchy | A prefab or model creates an instance, and an image or slice creates a sprite. A material dropped on a row is assigned to that entity. See [Drop files from the Project panel](hierarchy.md#drop-files-from-the-project-panel). |
| The Scene view | The same, placed under the pointer. See [Drop files into the scene](scene-view.md#drop-files-into-the-scene). |
| A slot in the Inspector | Sets the slot, if the file is the right kind. See [Slots](inspector.md#slots). |
| The list in **Build Settings** | Adds scenes to the build. |
| A group in **Addressables** | Makes the files addressable in that group. |
| The Sprite row of the **Animation** window | Adds slices as frames of the clip. |

You can place one prefab or model per drag.

To make prefabs, drag entities from the Hierarchy onto a folder. See [Make a prefab and place instances](../concepts/scenes-and-prefabs.md#make-a-prefab-and-place-instances).

## Show in Explorer and Copy Path

Right-click a file, a folder or empty space for these commands.

| Command | Description |
| --- | --- |
| **Show in Explorer** (Windows), **Reveal in Finder** (macOS), **Open Containing Folder** (Linux) | Opens your file manager at the file, or at the open folder. |
| **Copy Path** | Copies the full path on disk. |
| **Copy Relative Path** | Copies the path from the project folder, such as `assets/models/door.fbx`. |

With several files selected, each path goes on its own line.

## Search

Type in the search box to search every folder. A file matches when its name contains every word you type. Use `t:` to filter by kind.

| Search | Finds |
| --- | --- |
| `door` | Files with "door" in their name. |
| `t:image` | Images. |
| `t:model door` | Models with "door" in their name. |

The kinds are `image`, `model`, `scene`, `prefab`, `script`, `shader`, `material`, `audio`, `controller`, `animationclip`, `uidocument`, `stylesheet`, `rust`, `webscript`, `dataasset`, `font` and `text`. Part of a kind works, so `t:anim` finds clips. Use `t=` to match a kind exactly. Search shows files only. To clear it, click **×** or open a folder.

## Import settings

Select an image, model, sound or text file under `assets` to see its import settings in the Inspector. Change them, then click **Apply** to import the file again, or **Revert** to undo your changes. See [Importing](../concepts/assets.md#importing), and for each kind, [Textures](../graphics/textures.md), [Models](../graphics/models.md) and [Audio sources](../audio/sources.md).

If you select something else or quit before you apply, the editor asks whether to **Apply** (Enter) or **Revert** your changes. **Cancel** (Escape) takes you back to the file.

A selected folder under `assets` shows whether it's addressable, and its files. See [Addresses and labels](../concepts/assets.md#addresses-and-labels).

### Several files at once

Select several images, or several models in any mix of glTF, GLB, FBX and OBJ, to edit their import settings together. A dash marks a setting whose values differ. A change applies to all of them.

For any other mix, the Inspector lists how many of each kind you selected under **Narrow the selection:**. Click a kind to select only those.

## Scripts in the Inspector

Select a script to see its text and the components it declares in the Inspector. Style sheets, Rust files and web scripts show their text too.

## Packages' files

When your game has packages, a switch at the left end of the top bar lets you choose the project or a package. **Manage Packages...** opens the Package Manager. See [Use packages](../packages/using.md).

## Files changed outside the editor

The editor picks up files you add, rename or delete outside it, such as with a Git pull, and imports them. **File ▸ Refresh** (Ctrl+R) reads every folder again and builds the scripts.

## See also

- [Assets, identities and addresses](../concepts/assets.md)
- [The Inspector](inspector.md)
- [The Hierarchy](hierarchy.md)
- [Version Control](version-control.md)
