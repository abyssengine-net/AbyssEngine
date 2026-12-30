# Assets, identities and addresses

Assets are the files your game is made of, such as models, images, sounds, scenes and prefabs. This page covers how the editor tracks and imports them, how your code loads them, and how a build packs them.

## The assets folder

Everything your game ships that isn't code goes in `assets/`, which the **Project** panel shows. For the rest of the project folder, see [Your first project](../getting-started/first-project.md#the-project-folder).

| Kind | Files |
| --- | --- |
| Images | `.png`, `.jpg`, `.jpeg`, `.bmp`, `.tga`, `.webp`, and `.hdr` or `.exr` for a sky |
| Models | `.gltf`, `.glb`, `.fbx`, `.obj` |
| Sounds | `.wav`, `.ogg`, `.mp3`, `.flac` |
| The engine's own | `.scene`, `.prefab`, `.mat`, `.anim`, `.controller`, `.ui`, `.css` |

## Sidecars and identities

Next to every file in `assets/`, the editor writes a **sidecar** with `.abyss` added to the name, such as `abyss_logo.png.abyss`. The Project panel hides sidecars. Commit them with their files.

A sidecar holds the file's identity and import settings and, once the file is addressable, its address, labels and group. Scenes, references and keys find a file by its identity, so they keep working when the file moves.

### Moving, renaming and copying

Move and rename files in the **Project** panel, and their sidecars move with them. If you use another program, such as a file manager or `git mv`, move the `.abyss` file too. A file without a sidecar is a new file to the editor, with a new identity. A copy gets a new identity and keeps the original's import settings.

## Importing

The editor imports each source file into `cache/` in the form the engine uses. `cache/` is left out of version control. If you delete it, the editor imports everything again. To import again by hand, right-click files or a folder in the Project panel and choose **Reimport**.

Select a file in the Project panel to see its import settings in the **Inspector**. Click **Apply** to import with your changes, or **Revert** to drop them. For the settings, see [Textures](../graphics/textures.md) and [Sounds and audio sources](../audio/sources.md#import-settings).

### Models

Models are imported in meters with +Y up, so an FBX file made +Z up in centimeters arrives upright and at its size. The editor makes a prefab from each model (see [Models are prefabs](scenes-and-prefabs.md#models-are-prefabs)).

In the **Materials** section of the import settings, drop a material file on a slot to draw with it, or click **Extract Materials** to write each material as a `.mat` file you can edit. See [Models](../graphics/models.md) for every setting.

## Addresses and labels

A build takes the scenes ticked in **File ▸ Build Settings...** and everything they use. An asset your code loads by name has to be **Addressable**.

1. Select the asset in the Project panel.
2. In the Inspector, tick **Addressable** under its name.
3. Type an **address**, or click **Simplify** to use the file name.
4. To load several assets together, click **+ Label** and pick a label or type a new one.

Tick a folder to make every file inside it addressable by the folder's address plus its path inside, such as `enemies/grunt.prefab`.

Each address belongs to one file, and it can't be another file's path. The Inspector won't keep such an address. If one comes about another way, such as by ticking a folder, the build stops and says which files to change.

Each group is a pack. Set an asset's **Group** in its Inspector. **Default** goes into `game.abypack` with the build's scenes, and each other group gets its own pack. Mark a group as an **add-on** to keep its pack out of the game (see [Add-ons](#add-ons)).

### The Addressables window

**Window ▸ Addressables** lists addressable assets by group.

| Action | Result |
| --- | --- |
| **Build Packs** | Writes every pack without building the executable. |
| Right-click a group | **Rename**, **Delete** or mark it **Add-on**. |
| Drag files from the Project panel onto a group | Makes them addressable in that group. |

## Keys in code

The build writes a typed **key** into your code for each addressable asset. `Addresses` has a class for each folder and a key for each file, named without its extension. `Labels` has a key for each label, and `Shaders` has one for each shader in `shaders/`.

| Address | Key |
| --- | --- |
| `scenes/moons.scene` | `Addresses.Scenes.Moons` |
| A clip `Run` of `characters/fox.glb` | `Addresses.Characters.Fox.Run` |
| A material `Wood` of `models/door.gltf` | `Addresses.Models.Door.Materials.Wood` |
| A sound track `Music` of `cutscenes/intro.mp4` | `Addresses.Cutscenes.Intro.Tracks.Music` |
| `fonts/titans.fnt`, imported into a font by a package | `Addresses.Fonts.Titans` |
| A slice `Run0` of `sprites/hero.png`, cut into sprites | `Addresses.Sprites.Hero.Slices.Run0` |
| An image `Sheet` a package's importer made of `sprites/hero.ase` | `Addresses.Sprites.Hero.Images.Sheet` |
| `items/sword.asset`, a data asset | `Addresses.Items.Sword` |
| A data asset `Axe` a package's importer made of `items/weapons.items` | `Addresses.Items.Weapons.Data.Axe` |
| A sound `Jump` a package's importer made of `sfx/ui.bank` | `Addresses.Sfx.Ui.Sounds.Jump` |
| A mesh `Model` a package's importer made of `props/tree.vox` | `Addresses.Props.Tree.Meshes.Model` |
| A clip `Walk` a package's importer made of `sprites/hero.ase` | `Addresses.Sprites.Hero.Walk` |
| A second prefab `Arena` a package's importer made of `levels/one.level` | `Addresses.Levels.One.Prefabs.Arena` |

The Inspector shows an addressable asset's key under **Group**, ready to copy. Keys have types, such as `PrefabAddress` and `ClipAddress`, so passing a clip where a prefab goes doesn't compile. A data asset's key is typed by its kind, such as `DataAddress<Weapon>`. A file a package's importer reads gets the key of what its import made first, such as a `FontAddress` or an `ImageAddress`, once the editor has imported it. Loading by a string is build error `ABYSS026`.

The keys are in `obj/abyss/Addresses.g.cs`. The editor rewrites that file as you add, rename or move assets, so your code editor shows new keys right away. The build writes it again before it compiles.

To keep an asset in a save file, store its key's `Id`, and make a key from it with `PrefabAddress.FromId(id)` when you read it back.

## Load assets from code

Systems load through `context.Assets`, and flows through `flow.Assets`.

```csharp
PrefabId enemy = context.Assets.LoadPrefab(Addresses.Enemy);
ClipId run = context.Assets.LoadClip(Addresses.Characters.Fox.Run);
IReadOnlyList<PrefabId> wave = context.Assets.LoadPrefabs(Labels.Wave1);
```

A load returns an id right away, and the asset arrives in the background. `StateOf(id)` returns `Loading`, `Loaded` or `Failed`, and a flow can wait with `await flow.Loaded(id)`. Loading the same asset again returns the same id. `Release` gives one load back, and the asset unloads when none are left.

## References in components

A reference field shows as a slot in the Inspector. Drop a file or an entity on it. References hold identities, so moving or renaming a file doesn't break them.

| Field | What the slot takes | How you read it |
| --- | --- | --- |
| `PrefabRef` | A `.prefab` or a model | `context.Assets.LoadPrefab(spawner.Enemy)` |
| `AudioClipRef` | A sound file | `context.Assets.LoadAudioClip(door.Creak)` |
| `SceneRef` | A `.scene` | `context.Scenes.Load(door.Next)` |
| `EntityRef` | An entity of the scene | `follower.Target.Entity`, when `IsNone` is false |
| `AssetRef<T>` | A `.asset` file of the kind `T` (see [Data assets declared in code](csharp.md#data-assets-declared-in-code)) | `context.Assets.Data(wielder.Held)` |
| `FileRef` | Files with the extension its `[FileKind]` names | `world.ReadFile(level.Layout)`, the file's bytes |

A build packs every prefab, sound and scene a reference names, addressable or not, and every file a scene's references reach. What an addressable group holds stays in that group's pack. To place a prefab from code, see [Instance prefabs from code](scenes-and-prefabs.md#instance-prefabs-from-code). Inside a prefab, each instance's references name its own parts, so a wheel names the body of its own car.

## Packs

A built game reads its assets from packs, which **Build** writes beside the executable.

- `game.abypack` holds the ticked scenes and everything they reach, the Default group, and the game's UI documents.
- Each other group's pack holds that group's assets and what they reach.
- A file in no group that two packs need goes into both. Give it a group to keep one copy.

See [Build and run your game](../getting-started/build.md).

### Add-ons

An add-on group's pack doesn't ship with the game. The build writes it into a folder beside the game's, such as `builds/win64-addons`, with a list of the add-ons. Add-ons are always compressed for size, as players download them. Upload that folder as it is to your host.

When the game starts, it attaches the listed add-ons it finds in `addons` in the player's folder, where downloads go, and in `addons` beside the main pack, where a store installs DLC. To attach a pack later, call `flow.Packs.Attach(file)` from a flow.

### Downloading add-ons

Set where the game downloads add-ons in **Edit ▸ Project Settings… ▸ Add-ons**.

| Property | Description |
| --- | --- |
| **Content Address** | Where the add-ons are hosted, such as `https://cdn.example.com/knight/{platform}/`. `{platform}` becomes the build folder name, such as `win64`. |
| **File Names** | **With Hash** names each build of an add-on by its SHA-256. **Plain** uses names like `levels.abypack`. |
| **Check on Start** | Reads the host's list as the game starts, so players get new add-ons without a game update. |

Upload the add-ons before the list. Start a download from a flow:

```csharp
await flow.Packs.Checked;
AddOn castle = flow.Packs.AddOns.First(addOn => addOn.Name == "Castle");
AddOnDownload download = flow.Packs.Download(castle);      // download.Progress goes from 0 to 1
if (await download == AddOnDownloadState.Attached)
{
    PrefabId tower = flow.Assets.LoadPrefab(Addresses.Tower);
}
```

A download that stops picks up where it left off next time. For a web game, a host on another address has to send `Access-Control-Allow-Origin` naming the page's site.

### Trying add-ons on your computer

The **Add-ons** list in the **Game** panel's top row sets how Play treats your add-on groups.

| Option | Description |
| --- | --- |
| **Attached** | Every add-on is attached, and downloads finish right away. |
| **To Download** | The game plays as a new player with no add-ons. Use it to try a loading screen. |

The **Test Server**, at the bottom of the **Add-ons** settings page, serves your `builds` folder at `http://127.0.0.1:8790/`. Tick **Serve Add-ons** to have **Build And Run** use it. **Speed** slows it and **To Download** to 16, 4 or 1 MB/s.

While **Serve Add-ons** is ticked, the Test Server answers your network too, at this computer's address there, which the page shows, such as `http://192.168.1.20:8790/`. A phone or another computer on the same network can download from it, and **Build And Run** on an iPhone or iPad points the game at that address. The first time, your firewall may ask whether the editor may accept connections: allow it on private networks. On an iPhone, iOS asks whether the game may reach the local network the first time it does: allow it, then start the game again, as it reads its list of add-ons as it starts. **Build And Run** on Android points the game at `http://127.0.0.1:8790/` and carries it over the USB cable, so the phone needs no network and nothing asks.

## Packages' assets

A package's files work like your own. The engine names them by the package id, such as `acme.demo://models/rock.glb`, and its keys are in its namespace, such as `Acme.Demo.Addresses.Materials.Stone`. Use the switch at the left of the Project panel's bar to browse them.

## In the Scripting API

- [AssetAccess](../../api/abyss.core.assetaccess.md): assets loaded, made and let go of from a system.
- [PrefabRef](../../api/abyss.core.prefabref.md), [AudioClipRef](../../api/abyss.core.audioclipref.md), [SceneRef](../../api/abyss.core.sceneref.md), [EntityRef](../../api/abyss.core.entityref.md), [AssetRef\<T\>](../../api/abyss.core.assetref-1.md) and [FileRef](../../api/abyss.core.fileref.md): the references a component holds.
- [PackAccess](../../api/abyss.core.packaccess.md): add-ons and other packs attached and taken away while the game plays.

## See also

- [Scenes and prefabs](scenes-and-prefabs.md)
- [C# in a game](csharp.md)
- [Build and run your game](../getting-started/build.md)
- [Using packages](../packages/using.md)
