# Assets, identities and addresses

Assets are the files your game is made of, such as models, images, sounds, scenes and prefabs. This page covers how the editor tracks and imports them, how your code loads them, and how a build packs them.

## The assets folder

Everything your game ships that isn't code goes in `assets/`. The **Project** panel shows it, with `scripts/` and `shaders/` beside it, and picks up changes other programs make. For the rest of the project folder, see [Your first project](../getting-started/first-project.md#the-project-folder).

| Kind | Files |
| --- | --- |
| Images | `.png`, `.jpg` or `.jpeg`, `.bmp`, `.tga`, `.webp`, and `.hdr` or `.exr` for a sky |
| Models | `.gltf`, `.glb`, `.fbx`, `.obj` |
| Sounds | `.wav`, `.ogg`, `.mp3`, `.flac` |
| Scenes and prefabs | `.scene`, `.prefab` |
| Materials | `.mat` |
| Animation | `.anim` clips, `.controller` animator controllers |
| Interface | `.ui` documents, `.css` style sheets |

## Sidecars and identities

Next to every file in `assets/`, the editor writes a **sidecar** with `.abyss` added to the name, such as `abyss_logo.png.abyss`. The Project panel hides sidecars. Commit them with their files.

A sidecar is a small JSON file. `guid` is the file's identity, 32 hex digits that never change. `import` holds the import settings that differ from the defaults. Once the file is addressable, the sidecar also holds its address, labels and group. A folder has a sidecar only while it's ticked **Addressable**.

```json
{
  "version": 3,
  "guid": "6d33cf113bfc4cd183855291b38be3c0",
  "import": {
    "filter": "bilinear",
    "wrap": "repeat",
    "compression": "lowquality",
    "maxSize": 256,
    "aniso": 6
  }
}
```

Scenes, prefabs, materials, references and keys find a file by its identity, so they keep working when the file moves.

### Moving, renaming and copying

Move and rename files in the **Project** panel, and their sidecars move with them. If you use another program, such as a file manager or `git mv`, move the `.abyss` file too. A file without a sidecar is a new file to the editor, with a new identity.

A copy gets a new identity and keeps the original's import settings. That's true for Ctrl+D, for copy and paste, and for copies made outside the editor. The original keeps its identity and address.

When a pull or a merge changes a sidecar, the editor reads it again, and imports the file again if its import settings changed.

## Importing

The editor imports each source file into `cache/` in the form the engine uses, and leaves the source as it is. `cache/` is hidden in the Project panel and left out of version control. If you delete it, the editor imports everything again.

A file is imported again when it or its import settings change, including while the editor was closed. Imports run in the background, with a spinner on the file's tile and a count in the status bar.

To import again by hand, right-click files or a folder in the Project panel and choose **Reimport**. Use it when a tool overwrites a file without changing its size or time, or to retry a failed import.

Pick a file in the Project panel to see its import settings in the **Inspector**. Click **Apply** to import with your changes, or **Revert** to drop them. Pick several images, or several models, to edit them together. A dash marks a setting where they differ.

### Textures

A new texture has mipmaps, a **Max Size** of 2048, bilinear filtering, repeat wrapping and Normal Quality compression. **Texture Type** sets the starting settings for Default, Normal Map, Sprite (2D and UI) or Single Channel. See [Textures](../graphics/textures.md) for every setting.

### Models

Models are glTF (`.gltf` or `.glb`), FBX or OBJ files. They're imported in meters with +Y up, so an FBX file made +Z up in centimeters arrives upright and at its size. An OBJ file is read as meters with +Y up.

The editor makes a prefab from each model's nodes (see [Models are prefabs](scenes-and-prefabs.md#models-are-prefabs)). In the **Materials** section of the import settings, drop a material file on a slot to draw with it, or click **Extract Materials** to write each material as a `.mat` file you can edit.

Click the arrow on a model's tile to show its meshes, materials, clips and skeleton. Drag them onto slots that take them, such as a mesh onto a **Mesh** slot. See [Models](../graphics/models.md) for every setting.

### Sounds

Sounds are WAV, OGG, MP3 or FLAC files. Their import settings, such as **Load Type** and **Compression Format**, are in [Sounds and audio sources](../audio/sources.md#import-settings).

## Addresses and labels

A build takes the scenes ticked in **File ▸ Build Settings...** and everything they use. An asset your code loads by name has to be **Addressable**.

1. Pick the asset in the Project panel.
2. In the Inspector, tick **Addressable** under its name.
3. Type an **address**, or click **Simplify** to use the file name. It starts as the path and can't contain `#`.
4. To load several assets together, click **+ Label** and pick a label or type a new one.

The address and labels are saved in the sidecar, so they survive moves. If two files have the same address, the first by path keeps it, and the Inspector shows it in amber.

Tick a folder to make every file inside it addressable by the folder's address plus its path inside, such as `enemies/grunt.prefab`. The files take the folder's labels and group.

### Groups

Each group is a pack. **Default** goes into `game.abypack` with the build's scenes. Each other group gets its own pack, named in lowercase letters and digits, such as `level2.abypack` for `Level 2`. Set an asset's **Group** in its Inspector. Groups are saved in `settings/addressables.json`.

Mark a group as an **add-on** to keep its pack out of the game, for DLC and downloads. See [Add-ons](#add-ons).

### The Addressables window

**Window ▸ Addressables** lists addressable assets by group.

- **New Group** adds a group. **Build Packs** writes every pack without building the executable. The search box finds assets by address, file, label or group.
- Click a group's band to fold it. Right-click it to **Rename** or **Delete** it, or to mark it **Add-on**. A deleted group's assets move to Default, which you can't rename, delete or make an add-on.
- Click a row to show its file in the Project panel. An amber address is one another file also has.
- Drag rows onto a group's band to move them. Drag files from the Project panel onto a band to make them addressable in that group.

A line under the buttons reports the last pack build.

## Keys in code

The build writes a typed **key** into your code for each addressable asset, and the editor keeps the keys up to date.

- `Addresses` has a class for each folder and a key for each file, named without its extension.
- `Labels` has a key for each label.
- `Shaders` has a key for each shader in `shaders/`.

| Address | Key |
| --- | --- |
| `pyramid` | `Addresses.Pyramid` |
| `scenes/moons.scene` | `Addresses.Scenes.Moons` |
| A clip `Run` of `characters/fox.glb` | `Addresses.Characters.Fox.Run` |
| A mesh `Frame` of `models/door.gltf` | `Addresses.Models.Door.Meshes.Frame` |
| A material `Wood` of `models/door.gltf` | `Addresses.Models.Door.Materials.Wood` |

Each word of the address is capitalized, so `main menu` becomes `MainMenu` and `frames_angle_0` becomes `FramesAngle0`. A name that would start with a digit gets an underscore, `_16`. If a name is taken by a folder, or by a file that differs only in its extension, the asset kind is added, so `coin.png` beside `coin.mat` is `CoinImage`. A mesh drawn with several materials gets a key for each, such as `BodySkin` and `BodyCloth`.

Keys have types, such as `PrefabAddress`, `SceneAddress` and `ClipAddress`, so passing a clip where a prefab goes doesn't compile. If a key's asset is removed, the code that uses the key stops building. The Inspector shows an addressable asset's key under **Group**, ready to copy.

Loading by a string is build error `ABYSS026`. Its message suggests the key you meant, or says why there's none.

To keep an asset in your own data, such as the sword in a save file, store the key's identity and make a key from it when you read it back:

```csharp
AssetGuid kept = Addresses.Swords.Long.Id;                                // written into the save
PrefabId sword = context.Assets.LoadPrefab(PrefabAddress.FromId(kept));   // read back, wherever the file is now
```

## Load assets from code

Systems load through `context.Assets` and `context.Scenes`, and flows through `flow.Assets` and `flow.Scenes`. See [C# in a game](csharp.md).

```csharp
PrefabId enemy = context.Assets.LoadPrefab(Addresses.Enemy);
ClipId run = context.Assets.LoadClip(Addresses.Characters.Fox.Run);
MeshId frame = context.Assets.LoadMesh(Addresses.Models.Door.Meshes.Frame);
MaterialId wood = context.Assets.LoadMaterial(Addresses.Models.Door.Materials.Wood);
ShaderId glow = context.Assets.LoadShader(Shaders.Glow);
IReadOnlyList<PrefabId> wave = context.Assets.LoadPrefabs(Labels.Wave1);
SceneId level = context.Scenes.Load(Addresses.Levels.First);
```

A load returns an id right away, and the asset arrives in the background. Ids are plain numbers you can keep in components and resources. `context.Assets.StateOf(id)` returns `Loading`, `Loaded` or `Failed`. A flow can wait for it:

```csharp
PrefabId boss = flow.Assets.LoadPrefab(Addresses.Boss);
if (await flow.Loaded(boss) == AssetState.Loaded) { /* ready to instance */ }
```

Loads are counted. Loading the same asset again returns the same id. `Release` gives one load back, and the asset unloads when none are left.

A model's material key loads the material the model is drawn with, including one you set in its **Materials** section. For scenes and prefab instances, see [Scenes and prefabs](scenes-and-prefabs.md).

## References in components

A reference field shows as a slot in the Inspector. Drop a file from the Project panel or an entity from the Hierarchy on it, or click the button beside it to pick from a list. Click a filled slot to find its file in the Project panel, or double-click to select it there.

References hold identities, so moving or renaming a file doesn't break them. An entity reference names the same entity each time the scene loads.

| Field | What it names | What the slot takes |
| --- | --- | --- |
| `PrefabRef` | A prefab | A `.prefab` or a model |
| `EntityRef` | Another entity | An entity of the scene |
| `AssetRef<T>` | A data asset of the kind `T` | A `.asset` file of that kind |
| `FileRef` | A file of a kind the engine doesn't read itself | Files with the extension its `[FileKind]` names |

### PrefabRef

```csharp
[AbyssComponent]
public partial struct Spawner
{
    public float Every;
    public PrefabRef Enemy;   // a slot that takes a prefab or a model
}

PrefabId enemy = context.Assets.LoadPrefab(spawner.Enemy);
```

A `PrefabRef` doesn't load anything. Call `LoadPrefab`, as [Instance prefabs from code](scenes-and-prefabs.md#instance-prefabs-from-code) shows. A build packs every prefab a `PrefabRef` names, addressable or not.

### EntityRef

```csharp
[AbyssComponent]
public partial struct Follower
{
    public float Speed;
    public EntityRef Target;   // a slot that takes an entity
}

if (!follower.Target.IsNone)
{
    ulong target = follower.Target.Entity;
}
```

Drag an entity onto the slot from the Hierarchy, or click its button to pick from the scene's entities. Click the slot to show its entity in the Hierarchy.

Inside a prefab, each instance's references name its own parts, so a wheel names the body of its own car. A reference keeps its entity through Stop, undo and prefab changes. Duplicate entities that refer to each other, and the copies refer to each other's copies.

### AssetRef

An `AssetRef<T>` names a data asset of the kind `T`, a struct marked `[DataAsset]` (see [Data assets declared in code](csharp.md#data-assets-declared-in-code)). Its slot takes only assets of that kind.

```csharp
[AbyssComponent]
public partial struct Wielder
{
    public AssetRef<Weapon> Held;
}

Weapon weapon = context.Assets.Data(wielder.Held);   // read the first time, then kept
```

`Data` returns a copy of the asset. `TryData` returns false if there's nothing to read. Data assets go into the main pack unless an Addressables group holds them.

### FileRef

A `FileRef` names a file the engine doesn't read itself, such as the Navigation package's `.abynav` navmeshes. `[FileKind]` sets which extension the slot takes:

```csharp
[AbyssComponent]
public partial struct Level
{
    [FileKind(".layout")]
    public FileRef Layout;
}

byte[] bytes = world.ReadFile(level.Layout);
```

`world.ReadFile` returns the file's bytes, and `TryReadFile` returns false if the game doesn't have the file. A build packs every file a scene's references reach. In the editor, an `[EditorOnly]` plugin can write such a file with `world.SaveAssetFile("levels/first.layout", bytes)`, which returns a `FileRef` to it.

## Packs

A built game reads its assets from packs. **Build** in **File ▸ Build Settings...** writes them beside the executable, and **Build Packs** in **Window ▸ Addressables** writes only the packs.

- `game.abypack` holds the ticked scenes and everything they reach, the Default group, and the game's UI documents.
- Each other group's pack holds that group's assets and what they reach.
- A ticked scene goes in the main pack even if it's in another group.
- A file in no group that two packs need goes into both. Give it a group to keep one copy.
- Files that nothing reaches and that aren't addressable are left out.

The build lists these cases, and **Last Build** in Build Settings shows each pack's size and contents. Keys find the same assets in a built game as in the editor. The game mounts every pack beside its executable when it starts, except packs built for another game. See [Build and run your game](../getting-started/build.md).

### Add-ons

An add-on group's pack doesn't ship with the game. The build writes it into a folder beside the game's, such as `builds/win64-addons` beside `builds/win64`. The folder also gets a list of the add-ons, named by the game's Version, such as `catalog_1.23.1.json`, or `catalog.json` (see [Downloading add-ons](#downloading-add-ons)).

Upload that folder as it is to your host. It holds only this build's add-ons. Earlier uploads stay on the host until you delete them.

A string table in an add-on group gets one pack for each language, so players download only their own. See [Strings players download](../localization/strings.md#strings-players-download).

When the game starts, it attaches the listed add-ons it finds in two folders:

- `addons` in the player's folder, where downloads go. The game looks here first.
- `addons` beside the main pack, where a store installs DLC.

Packs the list doesn't name, such as mods, aren't attached. Your code decides what to do with them.

To attach a pack later, use a flow, and check the file first:

```csharp
AddOn bonus = flow.Packs.AddOns.First(addOn => addOn.Name == "Bonus");
if (!flow.Packs.IsAttached(bonus) && flow.Packs.Check(bonus, file))   // its length and SHA-256 as built
{
    PackId attached = flow.Packs.Attach(file);                         // relative to the main pack's folder, or a whole path
    PrefabId gem = flow.Assets.LoadPrefab(Addresses.Gem);              // found in the add-on
    flow.Packs.Detach(attached);
}
```

`Attach` throws `InvalidOperationException` for another game's pack. Assets loaded from a pack stay loaded after `Detach`. `flow.Packs.AddOnOf("gem")` tells you which add-on an address needs. Loading an asset from an add-on that isn't attached logs a warning that names the add-on.

### Downloading add-ons

Set where the game downloads add-ons in **Edit ▸ Project Settings… ▸ Add-ons**. The settings are saved in `settings/addons.json`.

| Property | Description |
| --- | --- |
| **Content Address** | Where the add-ons are hosted, such as `https://cdn.example.com/knight/{platform}/`. With no address, the game downloads nothing. |
| **File Names** | **With Hash** (the default) names each build of an add-on by its SHA-256 and writes a list for each game version. **Plain** uses names like `levels.abypack` and one `catalog.json`. |
| **Check on Start** | Reads the host's list in the background as the game starts, so new add-ons reach players without a game update. |

`{platform}` becomes the build folder name (`win64`, `macos`, `linux64` or `web`), so you upload `builds/win64-addons` to `…/knight/win64/`. `{version}` becomes the game's **Version** from Player settings. Hover the box to see the address for your platform.

Use **With Hash** unless you replace files on the host by hand. Every version shares one folder and reads its own list, and a host's cache can't serve a stale build. Upload the add-ons before the list. To roll back, put an older list back.

Downloads go into `addons` in the player's folder. Start one from a flow, and show its progress from a system or a binding:

```csharp
await flow.Packs.Checked;                                  // the list at the address, or the one the game has
AddOn castle = flow.Packs.AddOns.First(addOn => addOn.Name == "Castle");
long size = flow.Packs.SizeToDownload([castle]);           // for "Download 34 MB?"
AddOnDownload download = flow.Packs.Download(castle);
// a system or a binding shows download.Progress, from 0 to 1, and download.Received of download.Size
if (await download == AddOnDownloadState.Attached)
{
    PrefabId tower = flow.Assets.LoadPrefab(Addresses.Tower);
}
```

- A download that stops, or that you stop with `download.Cancel()`, picks up where it left off next time. `Problem` says why a download failed.
- Downloads are checked against the list's length and SHA-256. A file that doesn't match is deleted.
- `flow.Packs.Updates` lists attached add-ons that have a newer build on the host. Downloading one replaces the old build.
- `flow.Packs.Remove(addOn)` detaches an add-on and deletes its download. A store's DLC is only detached.
- `flow.Packs.CheckList()` reads the host's list again.
- After reading the list, the game deletes downloads that no add-on names any more.

In a browser, add-ons are kept in the site's storage, which the browser may clear when space runs low. Upload `builds/web-addons` beside the game's page. A host on another address has to send `Access-Control-Allow-Origin` naming the page's site.

### Trying add-ons on your computer

The **Add-ons** list in the **Game** panel's top row sets how Play treats your add-on groups. It shows when the project has an add-on group. Set it before you press Play.

| Option | Description |
| --- | --- |
| **Attached** | Every add-on is attached, and downloads finish right away. |
| **To Download** | The game plays as a new player with no add-ons. A download takes as long as it would at the Test Server's **Speed**. |

Use **To Download** to try a loading screen. Until an add-on is downloaded, loading something only it holds finds nothing, and the log names the add-on.

The **Test Server**, at the bottom of the **Add-ons** settings page, serves your `builds` folder as a host would, at `http://127.0.0.1:8790/` (or the next free port). The **Logs** panel shows each request.

| Property | Description |
| --- | --- |
| **Serve Add-ons** | **Build And Run** points the game at the Test Server for its add-ons. |
| **Speed** | **Unlimited**, 16, 4 or 1 MB/s, for the Test Server and for **To Download**. |

With **Serve Add-ons**, a desktop game gets `--content http://127.0.0.1:8790/win64-addons/` on its command line, and a web game's page opens with `?content=/web-addons/`. The game reads the list there even with **Check on Start** off. The build keeps your Content Address, so a game you ship doesn't download from your computer. **Build And Run** for the web uses the Test Server whether **Serve Add-ons** is ticked or not.

These settings are saved on your computer, in the project's `cache` folder.

## Packages' assets

A package is a folder in `packages/` named by its id, such as `packages/acme.demo`, with its own `assets`, `shaders` and `scripts` folders and a `package.json`. The engine names its files by the package id, such as `acme.demo://models/rock.glb`. Use the switch at the left of the Project panel's bar to browse a package's files, which work like your own.

A package's keys are in its namespace, such as `Acme.Demo.Addresses.Materials.Stone` and `Acme.Demo.Shaders.Noise`. A build packs package files with the game's, so a built game doesn't need the package folder.

## Notes

- A reference from outside a prefab instance to a part inside it is saved as naming nothing when another instance of the same prefab has a part with the same identity. The log says when this happens.

## In the Scripting API

- [AssetAccess](../../api/abyss.core.assetaccess.md): assets loaded, made and let go of from a system.
- [AssetGuid](../../api/abyss.core.assetguid.md): an asset's identity.
- [PrefabAddress](../../api/abyss.core.prefabaddress.md), [SceneAddress](../../api/abyss.core.sceneaddress.md) and [AssetAddress](../../api/abyss.core.assetaddress.md): the keys code loads assets by.
- [PrefabRef](../../api/abyss.core.prefabref.md), [EntityRef](../../api/abyss.core.entityref.md), [AssetRef\<T\>](../../api/abyss.core.assetref-1.md) and [FileRef](../../api/abyss.core.fileref.md): the references a component holds.
- [FileKindAttribute](../../api/abyss.core.filekindattribute.md): which files a `FileRef` slot takes.
- [PackAccess](../../api/abyss.core.packaccess.md): add-ons and other packs attached and taken away while the game plays.
- [AddOn](../../api/abyss.core.addon.md) and [AddOnList](../../api/abyss.core.addonlist.md): an add-on as the build lists it, and the list.
- [AddOnDownload](../../api/abyss.core.addondownload.md) and [AddOnSettings](../../api/abyss.core.addonsettings.md): a download of an add-on, and where they come from.

## See also

- [Scenes and prefabs](scenes-and-prefabs.md)
- [C# in a game](csharp.md)
- [Build and run your game](../getting-started/build.md)
- [Using packages](../packages/using.md)
- [Making a package](../packages/making.md)
