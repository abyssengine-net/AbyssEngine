# The Project panel

The Project panel shows your project's files, with a folder tree on the left and the open folder's contents on the right. Open it with **Window ▸ Project** (Ctrl+5). On a Mac, use Cmd in place of Ctrl.

## The panel

Click a folder in the tree to open it. The bar along the top holds **+**, the path of the open folder and the search box. The **Size** slider at the bottom sets the tile size. Drag it all the way left to show a list.

| Folder | Contents |
| --- | --- |
| `assets` | Scenes, prefabs, images, models, sounds, materials, UI documents and other assets. See [The assets folder](../concepts/assets.md#the-assets-folder). |
| `shaders` | Your shaders, in WESL. |
| `scripts` | Your C# code. See [C# in a game](../concepts/csharp.md). |
| `rust` | Your Rust code. Shown once it has a file. See [Rust in a game](../concepts/rust.md). |
| `web` | Scripts for a web build's page. See [JavaScript in a web game](../web/javascript.md). |

Files show without their extension. An image's tile shows the image, and a material's tile shows the material on a sphere. The editor draws a material's picture when its tile first appears, and again after the material, its images or its shader change. Sliced images and models have an arrow on their tile. Click it to show the slices, or the model's meshes, materials, clips and **Skeleton**. You can drag each of these like a file.

In a Git repository, a mark on a tile shows a change since the last commit. See [Version Control](version-control.md).

When your game has packages, a switch at the left end of the top bar lets you choose the project or a package. See [Use packages](../packages/using.md).

## Select files

Click a file or folder to select it and show it in the Inspector. A script shows its text and the components it declares. Ctrl+click adds or removes a file, Shift+click selects a range, and dragging from empty space selects everything the rectangle touches.

Click the padlock at the right end of the panel's tab to lock the panel. It then stays in the folder it shows when you click slots in the Inspector.

## Open files

Double-click a file, or select it and click **Open**.

| File | Opens |
| --- | --- |
| Scene | In place of the open scene. The editor asks about unsaved changes first. |
| Prefab, UI document | On its own, for editing. See [Edit a prefab on its own](../concepts/scenes-and-prefabs.md#edit-a-prefab-on-its-own) and [UI documents](../ui/documents.md). |
| Model | Its prefab on its own, for viewing. |
| Animator controller, animation clip | In the **Animator** panel or the **Animation** window. |
| Slice | In the **Sprite Editor**, at that slice. |
| Script, shader, image, sound or text | In the program your computer uses for that file type. |

## Make files

1. Click **+**, or right-click in the Project panel and choose **Create**. Right-clicking a folder in the tree opens it, so the file is made there.
2. Choose the kind of file.
3. Type a name and press Enter.

The menu has folders, scripts, shaders under **Shader**, scenes, materials, noise, packed and render textures under **Texture**, animator controllers and animation clips under **Animation**, UI documents and style sheets under **UI**, string tables, web scripts and a Rust crate. It also has an item for each kind of data asset your code and packages declare. See [Data assets declared in code](../concepts/csharp.md#data-assets-declared-in-code).

Assets go under `assets`, scripts under `scripts` and shaders under `shaders`. In other folders, the item is grayed out.

### New scripts

**C# Script** creates `NewScript.cs`. Type a name, such as `Mover`, and the file and what it declares are named after it: a component, a system that moves each entity carrying the component up and logs its height, and a plugin that adds the system:

```csharp
[assembly: AbyssPlugin<MyGame.MoverPlugin>]

namespace MyGame;

[AbyssComponent]
[StructLayout(LayoutKind.Sequential)]
public partial struct Mover
{
    public float Speed = 1f;
}

public static partial class MoverSystem
{
    [AbyssSystem]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void UpdateMover(ref Transform transform, in Mover mover, in SystemContext context)
    {
        transform.TranslationY += mover.Speed * context.DeltaTime;
        Log.Info($"Y = {transform.TranslationY}");
    }
}

public sealed class MoverPlugin : IPlugin
{
    public void Build(Schedule schedule)
    {
        World world = schedule.World;
        MoverSystem.AddUpdateMover(schedule, world.Transform(), world.Component<Mover>());
    }
}
```

The editor builds your scripts, and the new component appears in **Add Component**. Add it to an entity and press Play: the entity rises, and the **Logs** panel shows its height. Then change the system to do what your game needs. See [C# in a game](../concepts/csharp.md).

To make a new script hold only a component, or an empty class, set **New C# Script** under **Scripts** in **Edit ▸ Preferences...**.

## Rename, move, copy and delete

| Command | Shortcut | Description |
| --- | --- | --- |
| **Rename** | F2 (Enter on a Mac) | Renames the file. Scenes and references still find it. |
| Move | Drag | Moves files onto a folder in the contents, the tree or the path bar. |
| **Duplicate** | Ctrl+D | Copies the selection beside itself with a number added, such as `pyramid 1.gltf`. A model's clip is copied into a clip file you can edit (see [Editing a model's clip](../animation/clips.md#editing-a-models-clip)). |
| **Copy**, **Cut**, **Paste** | Ctrl+C, Ctrl+X, Ctrl+V | Copies or moves the selection into the open folder. |
| **Delete** | Delete (Cmd+Backspace on a Mac) | Moves the selection to the Recycle Bin, or to the Trash on macOS and Linux, after asking. |

Renaming a script renames its component. If `Wobble.cs` declares one component named `Wobble`, renaming the file to `Bob.cs` renames the struct in your C# and in every scene and prefab that uses it. The system and plugin named after it are renamed too: `WobbleSystem`, its `UpdateWobble` and `WobblePlugin` become `BobSystem`, `UpdateBob` and `BobPlugin`. A script with no component renames the class named after it. Copying a script renames the same names in the copy.

Each copy is a new asset with its own ID. See [Moving, renaming and copying](../concepts/assets.md#moving-renaming-and-copying). You can't move files between top folders, or between the project and a package.

Ctrl+Z doesn't undo these commands. To get a deleted file back, restore it from the Recycle Bin or Trash. It keeps its ID.

## Files from outside the editor

Drag files or folders from your file manager onto the editor to copy them into the open folder.

The editor also picks up files you add, rename or delete outside it, such as with a Git pull. **File ▸ Refresh** (Ctrl+R) reads every folder again and builds the scripts.

## Drag files out of the panel

| Drop onto | Result |
| --- | --- |
| The Hierarchy | Creates an entity. See [Drop files from the Project panel](hierarchy.md#drop-files-from-the-project-panel). |
| The Scene view | The same, placed under the pointer. See [Drop files into the scene](scene-view.md#drop-files-into-the-scene). |
| A slot in the Inspector | Sets the slot, if the file is the right kind. See [Slots](inspector.md#slots). |
| The list in **Build Settings** | Adds scenes to the build. |
| A group in **Addressables** | Makes the files addressable in that group. |

To make prefabs, drag entities from the Hierarchy onto a folder. See [Make a prefab and place instances](../concepts/scenes-and-prefabs.md#make-a-prefab-and-place-instances).

## Show in Explorer and Copy Path

Right-click a file for **Show in Explorer** (**Reveal in Finder** on macOS, **Open Containing Folder** on Linux), **Copy Path** and **Copy Relative Path**, such as `assets/models/door.fbx`.

## Search

Type in the search box to search every folder. A file matches when its name contains every word you type. Use `t:` to filter by kind, such as `t:model door` for models with "door" in their name. Kinds include `image`, `model`, `scene`, `prefab`, `script`, `material` and `audio`, and part of a kind works, so `t:anim` finds clips.

## Import settings

1. Select an image, model, sound or text file under `assets`.
2. Change its import settings in the Inspector.
3. Click **Apply** to import the file again, or **Revert** to undo your changes.

Select several images, or several models, to edit their import settings together. See [Importing](../concepts/assets.md#importing), and for each kind, [Textures](../graphics/textures.md), [Models](../graphics/models.md) and [Audio sources](../audio/sources.md).

## See also

- [Assets, identities and addresses](../concepts/assets.md)
- [The Inspector](inspector.md)
- [The Hierarchy](hierarchy.md)
- [Version Control](version-control.md)
