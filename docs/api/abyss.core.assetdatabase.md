# AssetDatabase

Class in `Abyss.Core`, from `Abyss.Core`.

The name and kind of every file under the asset root.

```csharp
public sealed class AssetDatabase
```

## Remarks

A path is not an identity: a scene naming `models/pyramid.gltf#Mesh0/Primitive0` would silently lose the model when it moved. Bevy addresses assets by path, and its `AssetId::Uuid` is for assets registered in code (bevy\_asset 0.20.1, `src/id.rs:36`), so identities are the engine's own.

The identity lives in the engine's own sidecar, not Bevy's `.meta`: a meta picks its loader by a type-name string (bevy\_asset 0.20.1, `src/server/mod.rs:1438`), fails the load when it does not parse (`:1419`), is read by default (`src/lib.rs:323`), and has a format Bevy may change (`src/meta.rs:31`). The sidecar also holds the file's import settings, one per file, since Bevy loads a path once and ignores a second call's settings (`src/server/mod.rs:1787`), and its address and labels ([`AssetDatabase.AddressOf`](abyss.core.assetdatabase.md#addressof)).

A scan and three dictionaries: nothing is watched, cached or processed; rescan after a change.

## Properties

### AddressVersion

```csharp
public int AddressVersion { get; private set; }
```

How many times the addresses have changed: a file ticked, renamed or labeled, or the folder read again. What lists them asks it, and lists them again when it has moved.

### Root

```csharp
public string Root { get; }
```

The folder every path is relative to, but a package's; see [`UsePackages`](abyss.core.assetdatabase.md#usepackages).

### Packages

```csharp
public IReadOnlyDictionary<string, string> Packages { get; }
```

The packages whose files are known too, each by id, and the folder its files are in.

### Count

```csharp
public int Count { get; }
```

How many files are known.

### Notes

```csharp
public IReadOnlyList<string> Notes { get; private set; }
```

Anything that went wrong during the last scan, never fatal: a sidecar that cannot be read or written costs that one file its identity, and its path still works.

### Empty

```csharp
public static AssetDatabase Empty { get; }
```

An empty database, for a caller with no folder to scan: scenes read and written by paths alone.

### Parts

```csharp
public IEnumerable<(string Path, AssetGuid Id)> Parts { get; }
```

Everything importers made that has an identity of its own - each data asset, sound, clip and prefab, by its path, `items.csv#Sword`, and its identity - as the sidecars say: what the engine is told beside [`AssetDatabase.Files`](abyss.core.assetdatabase.md#files), so a slot naming one finds it.

### Files

```csharp
public IEnumerable<(string Path, AssetGuid Id)> Files { get; }
```

Every file the database knows, by its path relative to the root and its identity, in no order.

### Licenses

```csharp
public IReadOnlyList<(string Path, TextImport License)> Licenses { get; }
```

Every text file imported as a license, each by its path and what it says of the license, in order of their paths: what a build writes into the notices beside the game.

### Labels

```csharp
public IReadOnlyList<string> Labels { get; }
```

Every label an addressable file or folder has, each once, in order.

### Groups

```csharp
public IReadOnlyList<string> Groups { get; }
```

Every group a file or a folder is in, each once, in order; [`AssetAddress.DefaultGroup`](abyss.core.assetaddress.md#defaultgroup) only where something is in it.

### Addresses

```csharp
public IReadOnlyList<(string Path, AssetAddress Address)> Addresses { get; }
```

Every addressable file - on its own, or through its folder - by its path and what it is loaded by, in order of their paths: what a game finds by address.

### Entries

```csharp
public IReadOnlyList<(string Path, AssetAddress Address, bool Folder)> Entries { get; }
```

Every addressable entry, in order of their paths: a file addressable on its own, and a folder, which makes what is inside it addressable - not what is inside one ([`AssetDatabase.Inside`](abyss.core.assetdatabase.md#inside)).

## Methods

### UsePackages

```csharp
public bool UsePackages(IEnumerable<(string Id, string Folder)> packages)
```

Knows the files of `packages` too, from the next [`AssetDatabase.Refresh`](abyss.core.assetdatabase.md#refresh) on, in place of any it knew: each under its own folder (a package's `assets`, or `shaders`), named after the package's id, `acme.physics://models/rock.glb` ([`PackagePath`](abyss.core.packagepath.md)). None without a root.

**Parameters**

- `packages`

**Returns** Whether that is other packages than it knew, so it is worth reading again.

### NamePackages

```csharp
public void NamePackages(IReadOnlyDictionary<string, string> namespaces)
```

Says each package's namespace, by its id, which its keys are in: `Acme.Demo.Addresses.Rock` ([`AssetDatabase.KeyOf`](abyss.core.assetdatabase.md#keyof)). A package not named is in the namespace its id spells ([`PackageManifest.NamespaceOf`](abyss.core.packagemanifest.md#namespaceof)).

**Parameters**

- `namespaces`

### FileOf

```csharp
public string? FileOf(string path)
```

The file on the disk a path names, without its label: under [`AssetDatabase.Root`](abyss.core.assetdatabase.md#root), or under its package's folder; null for a database with no root, or a path in a package it does not know.

**Parameters**

- `path`

### OnDisk

```csharp
public string OnDisk(string path)
```

The file on the disk a path names: as [`AssetDatabase.FileOf`](abyss.core.assetdatabase.md#fileof) finds it, or under [`AssetDatabase.Root`](abyss.core.assetdatabase.md#root) as it is written where that finds none.

**Parameters**

- `path`

### Located

```csharp
public (string Root, string Inside) Located(string path)
```

The folder a path is in on the disk and its path there: [`AssetDatabase.Root`](abyss.core.assetdatabase.md#root) and the path as it is, or its package's folder and the path after its id. A path in a package not known is in the root, as it is written.

**Parameters**

- `path`

### Open

```csharp
public static AssetDatabase Open(string root, bool mint = true)
```

Scans a folder, giving every file in it an identity and keeping the ones it has.

**Parameters**

- `root`: The asset root.
- `mint`: Whether to write a sidecar for a file that has none; false for a read-only scan, as a game's.

**Exceptions**

- `DirectoryNotFoundException`: The root does not exist.

### Refresh

```csharp
public void Refresh(bool mint = true)
```

Scans the root again, keeping the identities of files that are still there.

**Parameters**

- `mint`: Whether to give a file with no sidecar one.

### IdOf

```csharp
public AssetGuid IdOf(string path)
```

The identity of a file, or [`AssetGuid.None`](abyss.core.assetguid.md#none) if it is not known.

**Parameters**

- `path`: A path relative to the root, with forward slashes, with or without a sub-asset label: the file's identity, or, for a data asset or a sound an importer made of it, `items.csv#Sword`, that asset's own.

A file that moved, as a [`AssetDatabase.Refresh`](abyss.core.assetdatabase.md#refresh) finds its identity elsewhere, is known by where it was too, while this database is open and nothing has taken the place: a scene loaded before the move names it by its old path, and a save must still write its identity. A file there now always answers for its path; one gone takes its old paths with it.

### PathOf

```csharp
public string? PathOf(AssetGuid id)
```

Where a file is now, or a data asset, a sound, a clip or a prefab an importer made of one, `items.csv#Sword`; `null` if nothing here carries that identity.

**Parameters**

- `id`: The identity a file, a data asset or a sound was written down under.

### SettingsOf

```csharp
public ImportSettings SettingsOf(string path)
```

How a file says it should be read, or [`ImportSettings.NothingSaid`](abyss.core.importsettings.md#nothingsaid), also for a path nothing here knows. The label is ignored: settings belong to the file.

**Parameters**

- `path`: A path relative to the root, with or without a sub-asset label.

### Set

```csharp
public bool Set(string path, ImportSettings settings)
```

Writes down how a file should be read, keeping its identity, or giving it one. Nothing loaded already changes: a handle keeps the settings it was made with, as Bevy's reload re-applies them (bevy\_asset 0.20.1, `src/server/mod.rs:576-583`).

**Parameters**

- `path`: A path relative to the root, with or without a sub-asset label.
- `settings`: How the file should be read from now on.

**Returns** Whether it was written; a complaint is in [`AssetDatabase.Notes`](abyss.core.assetdatabase.md#notes) if it was not.

### ClipsOf

```csharp
public ClipSettings ClipsOf(string path)
```

How a model's clips are imported - whether at all, and which loop - or [`ClipSettings.Default`](abyss.core.clipsettings.md#default). The label is ignored, as it is for [`AssetDatabase.SettingsOf`](abyss.core.assetdatabase.md#settingsof).

**Parameters**

- `path`: A path relative to the root, with or without a sub-asset label.

### ClipNamesOf

```csharp
public IReadOnlyList<string> ClipNamesOf(string path)
```

A model's clips by their names, as its import found them and its sidecar keeps them: what the build names the keys of its clips by, `Addresses.Fox.Walk`, which it cannot read from the model itself. None for a model not imported since, or with no clips.

**Parameters**

- `path`: A path relative to the root, with or without a sub-asset label.

### MeshPartsOf

```csharp
public IReadOnlyList<MeshPartName> MeshPartsOf(string path)
```

A model's meshes' parts by their names, as its import found them and its sidecar keeps them: what the build names the keys of its meshes by, `Addresses.Models.Door.Meshes.Frame`, which it cannot read from the model itself. None for a model not imported since.

**Parameters**

- `path`: A path relative to the root, with or without a sub-asset label.

### MaterialSlotsOf

```csharp
public IReadOnlyList<MaterialSlotName> MaterialSlotsOf(string path)
```

A model's materials by their labels and names, as its import found them and its sidecar keeps them: what the build names the keys of its materials by, `Addresses.Models.Door.Materials.Stone`, which it cannot read from the model itself. None for a model not imported since.

**Parameters**

- `path`: A path relative to the root, with or without a sub-asset label.

### BlendShapesOf

```csharp
public IReadOnlyList<BlendShapeName> BlendShapesOf(string path)
```

A model's blend shapes by their names and places, as its import found them and its sidecar keeps them: what the build names their keys by, `Addresses.Face.BlendShapes.Smile`, which it cannot read from the model itself. None for a model not imported since, or with none.

**Parameters**

- `path`: A path relative to the root, with or without a sub-asset label.

### BakesOf

```csharp
public IReadOnlyList<string> BakesOf(string path)
```

The bakers a model's meshes are baked by as it is imported, by their names, as its sidecar keeps them ([`Schedule.BakeInEditor`](abyss.core.schedule.md#bakeineditor)): `abyss.physics3d` for the shapes its Mesh Collider 3Ds are made of. None for a model baked by none.

**Parameters**

- `path`: A path relative to the root, with or without a sub-asset label.

### SetBakes

```csharp
public bool SetBakes(string path, IReadOnlyList<string> bakes)
```

Writes down the bakers a model's meshes are baked by, keeping everything else its sidecar says; nothing is written where they are what it keeps already.

**Parameters**

- `path`: A path relative to the root.
- `bakes`: The bakers' names, kept each once in the order of their names: each bakes a file of its own, so the order they are ticked in says nothing.

**Returns** Whether they are written; a complaint is in [`AssetDatabase.Notes`](abyss.core.assetdatabase.md#notes) where they could not be.

### ImporterSettingsOf

```csharp
public string? ImporterSettingsOf(string path)
```

What a package's importer of a file is set to, its settings' fields as a JSON object, as its sidecar keeps them; null where nothing is set, which is the settings' own start.

**Parameters**

- `path`: A path relative to the root, with or without a sub-asset label.

### MadeOf

```csharp
public IReadOnlyList<MadeAsset> MadeOf(string path)
```

What a package's or the game's importer made of a file the last time it imported it, in order, as its sidecar keeps them: what its keys are made of. None for a file not imported by one.

**Parameters**

- `path`: A path relative to the root, with or without a sub-asset label.

### SetMade

```csharp
public bool SetMade(string path, IReadOnlyList<MadeAsset> made)
```

Writes down what an importer made of a file, keeping everything else its sidecar says; nothing is written where it is what it keeps already.

**Parameters**

- `path`: A path relative to the root.
- `made`: What it made, in order.

**Returns** Whether it is written; a complaint is in [`AssetDatabase.Notes`](abyss.core.assetdatabase.md#notes) where it could not be.

### SetImporterSettings

```csharp
public bool SetImporterSettings(string path, string? settings)
```

Writes down what a package's importer of a file is set to, keeping everything else its sidecar says; nothing is written where it is what it keeps already.

**Parameters**

- `path`: A path relative to the root.
- `settings`: The settings' fields as a JSON object; null for none set.

**Returns** Whether they are written; a complaint is in [`AssetDatabase.Notes`](abyss.core.assetdatabase.md#notes) where they could not be.

**Exceptions**

- `ArgumentException`: `settings` is not a JSON object.

### VideoTracksOf

```csharp
public IReadOnlyList<VideoTrackName> VideoTracksOf(string path)
```

A video's sound tracks, as the editor read them from its header and its sidecar keeps them: what the build names the keys of its tracks by, `Addresses.Cutscenes.Intro.Tracks.Music`, which it cannot read from the video itself. None for a video not read since, or with no sound.

**Parameters**

- `path`: A path relative to the root.

### SetVideoTracks

```csharp
public bool SetVideoTracks(string path, IReadOnlyList<VideoTrackName> tracks)
```

Writes down a video's sound tracks, as its header lists them, keeping everything else its sidecar says; nothing is written where they are what it keeps already, so a video read again unchanged leaves its sidecar alone.

**Parameters**

- `path`: A path relative to the root.
- `tracks`: Its sound tracks, in the file's order: [`VideoTrackName.Of`](abyss.core.videotrackname.md#of).

**Returns** Whether they are written; a complaint is in [`AssetDatabase.Notes`](abyss.core.assetdatabase.md#notes) where they could not be.

### SetClipNames

```csharp
public bool SetClipNames(string path, IReadOnlyList<string> names)
```

Writes down a model's clips by their names, as its import found them, keeping everything else its sidecar says; nothing is written where they are what it keeps already, so a model imported again unchanged leaves its sidecar alone.

**Parameters**

- `path`: A path relative to the root.
- `names`: Its clips' names, in the order its import found them.

**Returns** Whether they are written; a complaint is in [`AssetDatabase.Notes`](abyss.core.assetdatabase.md#notes) where they could not be.

### SetModelNames

```csharp
public bool SetModelNames(string path, IReadOnlyList<string> clips, IReadOnlyList<MeshPartName> meshes, IReadOnlyList<MaterialSlotName> materials, IReadOnlyList<BlendShapeName>? shapes = null)
```

Writes down a model's clips, its meshes' parts and its materials by their names, as its import found them, keeping everything else its sidecar says; nothing is written where they are what it keeps already, so a model imported again unchanged leaves its sidecar alone.

**Parameters**

- `path`: A path relative to the root.
- `clips`: Its clips' names, in the order its import found them.
- `meshes`: Its meshes' parts, in the order its import found them: [`MeshPartName.Of`](abyss.core.meshpartname.md#of).
- `materials`: Its materials, in the order its import found them: [`MaterialSlotName.Of`](abyss.core.materialslotname.md#of).
- `shapes`: Its meshes' blend shapes, each once, in the order its import found them: [`BlendShapeName.Of`](abyss.core.blendshapename.md#of).

**Returns** Whether they are written; a complaint is in [`AssetDatabase.Notes`](abyss.core.assetdatabase.md#notes) where they could not be.

### Set

```csharp
public bool Set(string path, ImportSettings settings, ClipSettings clips)
```

Writes down how a file should be read and, for a model, how its clips are imported, keeping the identity it already has; see [`AssetDatabase.Set`](abyss.core.assetdatabase.md#set).

**Parameters**

- `path`: A path relative to the root, with or without a sub-asset label.
- `settings`: How the file should be read from now on.
- `clips`: How its clips are imported from now on.

**Returns** Whether it was written; a complaint is in [`AssetDatabase.Notes`](abyss.core.assetdatabase.md#notes) if it was not.

### MaterialsOf

```csharp
public MaterialRemap MaterialsOf(string path)
```

The material files a model's own materials are drawn as instead of as its import describes them, or [`MaterialRemap.None`](abyss.core.materialremap.md#none). The label is ignored, as it is for [`AssetDatabase.SettingsOf`](abyss.core.assetdatabase.md#settingsof).

**Parameters**

- `path`: A path relative to the root, with or without a sub-asset label.

### Set

```csharp
public bool Set(string path, ImportSettings settings, ClipSettings clips, MaterialRemap materials)
```

Writes down how a file should be read and, for a model, how its clips are imported and what its materials are drawn as, keeping the identity it already has; see [`AssetDatabase.Set`](abyss.core.assetdatabase.md#set).

**Parameters**

- `path`: A path relative to the root, with or without a sub-asset label.
- `settings`: How the file should be read from now on.
- `clips`: How its clips are imported from now on.
- `materials`: What its materials are drawn as from now on.

**Returns** Whether it was written; a complaint is in [`AssetDatabase.Notes`](abyss.core.assetdatabase.md#notes) if it was not.

### AudioOf

```csharp
public AudioImport AudioOf(string path)
```

How a sound clip is kept, or [`AudioImport.Default`](abyss.core.audioimport.md#default). The label is ignored, as it is for [`AssetDatabase.SettingsOf`](abyss.core.assetdatabase.md#settingsof).

**Parameters**

- `path`: A path relative to the root, with or without a sub-asset label.

### SetAudio

```csharp
public bool SetAudio(string path, AudioImport audio)
```

Writes down how a sound clip is kept, keeping the identity it already has and what else its sidecar says; see [`AssetDatabase.Set`](abyss.core.assetdatabase.md#set).

**Parameters**

- `path`: A path relative to the root.
- `audio`: How the clip is kept from now on.

**Returns** Whether it was written; a complaint is in [`AssetDatabase.Notes`](abyss.core.assetdatabase.md#notes) if it was not.

### Set

```csharp
public bool Set(string path, ImportSettings settings, ClipSettings clips, MaterialRemap materials, AudioImport audio)
```

Writes down everything a file's sidecar says of how it is read, keeping the identity it already has; see [`AssetDatabase.Set`](abyss.core.assetdatabase.md#set).

**Parameters**

- `path`: A path relative to the root, with or without a sub-asset label.
- `settings`: How the file should be read from now on.
- `clips`: How its clips are imported from now on.
- `materials`: What its materials are drawn as from now on.
- `audio`: How a sound clip is kept from now on.

**Returns** Whether it was written; a complaint is in [`AssetDatabase.Notes`](abyss.core.assetdatabase.md#notes) if it was not.

### SpritesOf

```csharp
public SpriteSheet SpritesOf(string path)
```

How an image is drawn as sprites - its Sprite Mode - and the slices it is cut into, or [`SpriteSheet.None`](abyss.core.spritesheet.md#none). The label is ignored, as it is for [`AssetDatabase.SettingsOf`](abyss.core.assetdatabase.md#settingsof).

**Parameters**

- `path`: A path relative to the root, with or without a sub-asset label.

### SetSprites

```csharp
public bool SetSprites(string path, SpriteSheet sprites)
```

Writes down an image's Sprite Mode and slices, keeping the identity it already has and what else its sidecar says; see [`AssetDatabase.Set`](abyss.core.assetdatabase.md#set).

**Parameters**

- `path`: A path relative to the root.
- `sprites`: Its Sprite Mode and slices from now on.

**Returns** Whether it was written; a complaint is in [`AssetDatabase.Notes`](abyss.core.assetdatabase.md#notes) if it was not.

### TextImportOf

```csharp
public TextImport TextImportOf(string path)
```

What a text file is imported as, or [`TextImport.Default`](abyss.core.textimport.md#default).

**Parameters**

- `path`: A path relative to the root.

### SetTextImport

```csharp
public bool SetTextImport(string path, TextImport text)
```

Writes down what a text file is imported as, keeping the identity it already has and what else its sidecar says; see [`AssetDatabase.Set`](abyss.core.assetdatabase.md#set).

**Parameters**

- `path`: A path relative to the root.
- `text`: What it is imported as from now on.

**Returns** Whether it was written; a complaint is in [`AssetDatabase.Notes`](abyss.core.assetdatabase.md#notes) if it was not.

### PlatformsOf

```csharp
public TexturePlatforms PlatformsOf(string path)
```

What a texture is imported as on each platform that overrides its Default, or [`TexturePlatforms.None`](abyss.core.textureplatforms.md#none).

**Parameters**

- `path`: A path relative to the root.

### SettingsFor

```csharp
public ImportSettings SettingsFor(string path, TexturePlatform platform)
```

How a texture is imported for `platform`: its settings with that platform's Max Size and Compression where its tab overrides them; see [`TexturePlatforms.Apply`](abyss.core.textureplatforms.md#apply).

**Parameters**

- `path`: A path relative to the root.
- `platform`: The platform it is imported for.

### SetPlatforms

```csharp
public bool SetPlatforms(string path, TexturePlatforms platforms)
```

Writes down what a texture is imported as on the platforms that override its Default, keeping the identity it already has and what else its sidecar says; see [`AssetDatabase.Set`](abyss.core.assetdatabase.md#set).

**Parameters**

- `path`: A path relative to the root.
- `platforms`: Its platforms' overrides from now on.

**Returns** Whether it was written; a complaint is in [`AssetDatabase.Notes`](abyss.core.assetdatabase.md#notes) if it was not.

### Set

```csharp
public bool Set(string path, ImportSettings settings, ClipSettings clips, MaterialRemap materials, AudioImport audio, SpriteSheet sprites)
```

Writes down everything a file's sidecar says of how it is read, its slices too, keeping the identity it already has; see [`AssetDatabase.Set`](abyss.core.assetdatabase.md#set).

**Parameters**

- `path`: A path relative to the root, with or without a sub-asset label.
- `settings`: How the file should be read from now on.
- `clips`: How its clips are imported from now on.
- `materials`: What its materials are drawn as from now on.
- `audio`: How a sound clip is kept from now on.
- `sprites`: An image's Sprite Mode and slices from now on.

**Returns** Whether it was written; a complaint is in [`AssetDatabase.Notes`](abyss.core.assetdatabase.md#notes) if it was not.

### AddressOf

```csharp
public AssetAddress? AddressOf(string path)
```

What an addressable file or folder is loaded by, or null for one that is not addressable. A file inside an addressable folder is addressable through it, whatever its own sidecar says: the folder's address and its path inside it, with the folder's labels and group ([`AssetDatabase.FolderOf`](abyss.core.assetdatabase.md#folderof)).

**Parameters**

- `path`: A path relative to the root, with or without a sub-asset label: a file's, or a folder's.

### FolderOf

```csharp
public string? FolderOf(string path)
```

The addressable folder `path` is inside, and addressable through - the outermost, where one is inside another - or null for none.

**Parameters**

- `path`: A file's or a folder's path relative to the root.

### SetAddress

```csharp
public bool SetAddress(string path, AssetAddress? address)
```

Makes a file or a folder addressable, under an address, with labels and in a group, or, given null, not, keeping a file's identity and how it is read. Written at once: nothing is imported again. A folder's sidecar is beside it, `enemies.abyss`, made when it is ticked and taken away when not.

**Parameters**

- `path`: A path relative to the root: a file's, with or without a sub-asset label, or a folder's.
- `address`: What it is loaded by from now on, or null.

**Returns** Whether it was written; a complaint is in [`AssetDatabase.Notes`](abyss.core.assetdatabase.md#notes) if it was not.

### Regroup

```csharp
public int Regroup(string from, string to)
```

Puts every file and folder of group `from` in group `to`: a group renamed, or one deleted, its entries going to [`AssetAddress.DefaultGroup`](abyss.core.assetaddress.md#defaultgroup).

**Parameters**

- `from`
- `to`

**Returns** How many were moved; a complaint is in [`AssetDatabase.Notes`](abyss.core.assetdatabase.md#notes) for each that could not be.

### Addressed

```csharp
public string? Addressed(string address)
```

The file an address names, or null for an address no file has. Where two files have one, the first by path, which [`AssetDatabase.Repeated`](abyss.core.assetdatabase.md#repeated) says.

**Parameters**

- `address`: The address, matched exactly.

### KeyOf

```csharp
public string? KeyOf(string path)
```

What a game's code loads an addressable file by, as its build writes it from the sidecars: `Addresses.Scenes.Moons`. Null for a file that is not addressable, of a kind no key loads - a stylesheet, a UI document - or whose address another file has before it by path.

**Parameters**

- `path`: A path relative to the root, with or without a sub-asset label.

### KeyOf

```csharp
public string? KeyOf(string path, string piece)
```

What a game's code loads a piece of an addressable model by, its clip or its mesh's part, as its build writes it: `Addresses.Models.Door.Meshes.Frame`. Null for a piece its sidecar does not name, and wherever [`AssetDatabase.KeyOf`](abyss.core.assetdatabase.md#keyof) is null for the model.

**Parameters**

- `path`: The model's path relative to the root.
- `piece`: A clip's name, `Walk`, or a mesh's part's label, `Mesh0/Primitive0`.

### Repeated

```csharp
public bool Repeated(string address)
```

Whether more than one file has the address `address`.

**Parameters**

- `address`

### Labeled

```csharp
public IReadOnlyList<string> Labeled(string label)
```

The addressable files with a label, their own or their folder's, by path, in order of their paths.

**Parameters**

- `label`: The label, matched exactly.

### Inside

```csharp
public IReadOnlyList<(string Path, AssetAddress Address)> Inside(string folder)
```

The files an addressable folder makes addressable, by path and address, in order of their paths.

**Parameters**

- `folder`: The folder's path relative to the root.

### Resolve

```csharp
public string? Resolve(AssetGuid id, string? path)
```

Resolves a reference that may name a file by identity, by path, or by both: the identity wins, so a scene written before the file moved still opens; the path answers where there is no database or sidecar.

**Parameters**

- `id`: The identity the reference carries, or [`AssetGuid.None`](abyss.core.assetguid.md#none).
- `path`: The path the reference carries, or `null`.

**Returns** The path to load, or `null` if the reference names nothing findable.

### Source

```csharp
public static string Source(string path)
```

The file part of a path, without the sub-asset label a container path carries: the identity is the file's, the thing that can be moved.

**Parameters**

- `path`: A path, with or without a label.

### Label

```csharp
public static string? Label(string? path)
```

The sub-asset label of a path, or `null` if it names a whole file.

**Parameters**

- `path`: A path, with or without a label.

### Holds

```csharp
public bool Holds(string path)
```

Whether the sidecar of `path` says what this database holds of it, word for word as it would write it: false for one something else wrote since - a merge, a tool, a person - which [`AssetDatabase.Refresh`](abyss.core.assetdatabase.md#refresh) reads, and for a file or a folder this does not know.

**Parameters**

- `path`: The file's or folder's path relative to the root, with forward slashes.

### SidecarFor

```csharp
public static string SidecarFor(string file)
```

Where a source file's sidecar lives.

**Parameters**

- `file`: The absolute path of the source file.

### CopySidecar

```csharp
public static string? CopySidecar(string from, string to)
```

Gives the copy of a file a sidecar of its own: the original's settings under an identity nothing else has, and no address until it is ticked, as a copy is another asset. A sidecar from a later build, or one that cannot be read, is not copied.

**Parameters**

- `from`: The absolute path of the original.
- `to`: The absolute path of its copy.

**Returns** Why the copy was given none, or null when it was given one - or when the original has none to give, and the copy is given an identity when the project is next read, as any new file is.

## Constants

### Sidecar

```csharp
public const string Sidecar = ".abyss"
```

The extension of the file that holds a source's identity: not `.meta`, which Bevy reads as its own.

### SidecarVersion

```csharp
public const int SidecarVersion = 1
```

The version of the sidecar format this build writes and reads.

A sidecar of any other is refused rather than misread, and left as it is, so no two files are handed one identity.
