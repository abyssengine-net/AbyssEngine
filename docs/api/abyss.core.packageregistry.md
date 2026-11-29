# PackageRegistry

Class in `Abyss.Core`, from `Abyss.Core`.

The registry: a folder of packages as their authors made them, every version an archive, `acme.physics/1.2.0.abypackage`, which a game installs from, Export writes into, and a file sent or downloaded is added to; never changed by a game's edits to its copy.

```csharp
public sealed class PackageRegistry
```

## Remarks

Where it is is the editor's preference; [`PackageRegistry.DefaultFolder`](abyss.core.packageregistry.md#defaultfolder) where it says none, one for each person on the machine.

## Constructors

### PackageRegistry

```csharp
public PackageRegistry(string folder)
```

The registry at `folder`, made where it is not there yet as anything is put into it.

**Parameters**

- `folder`

## Properties

### DefaultFolder

```csharp
public static string DefaultFolder { get; }
```

Where the registry is where the editor's preferences name nowhere: the person's own local application data, `%LOCALAPPDATA%\AbyssEngine\Registry`, `~/.local/share/AbyssEngine/Registry`.

### Folder

```csharp
public string Folder { get; }
```

Its folder, whole.

## Methods

### Revert

```csharp
public PackageChanges Revert(string id, string home, Action<string> putInTrash)
```

Restores the game's copy of its package `id` in `home` to the registry's version: changed files rewritten, deleted ones restored, added ones removed, and its hashes stored again. The game's versions of what this changes or removes go to the system's trash first, through `putInTrash`, so nothing of the person's is lost. Returns what it restored.

**Parameters**

- `id`
- `home`
- `putInTrash`

**Exceptions**

- `InvalidOperationException`: The game has no such package, or the registry lacks its version or cannot read it.
- [`PackageHeldException`](abyss.core.packageheldexception.md): A file it would change is held by another program; nothing was done.
- `IOException`: The trash refused the person's versions; nothing was done.

All of it happens, or nothing: every file it changes or removes is opened exclusively first, so one held by another program is reported before anything is done and before anything goes to the trash. A project file the engine wrote beside the package's files is not one of them and stays.

### ArchiveOf

```csharp
public string ArchiveOf(string id, string version)
```

Where the registry keeps a version of a package.

**Parameters**

- `id`
- `version`

### Packages

```csharp
public IReadOnlyList<RegisteredPackage> Packages(Action<string>? refused = null)
```

Every package it has, in order of their ids, each version oldest first; an archive that cannot be read, or is not where its id and version say, is told to `refused` and left out.

**Parameters**

- `refused`

### Find

```csharp
public RegisteredPackage? Find(string id)
```

A package the registry has, by its id; null where it has none of it.

**Parameters**

- `id`

### Add

```csharp
public string Add(string archive)
```

Copies the archive `archive` into the registry, having checked it is one and its files are as its hashes say; where it is now. One the registry has already, the same file, is where it was.

**Parameters**

- `archive`

**Exceptions**

- `FormatException`: It is not a package's archive, saying why.
- `InvalidOperationException`: The registry has another file of that version.

### Offer

```csharp
public (string Archive, bool Written) Offer(string folder)
```

Puts the package in `folder` into the registry at its manifest's version, as an archive, where the registry has none of it or other files at that version: what the editor does with the engine's own packages, which change at one version during development. A person's version goes in by [`PackageRegistry.Add`](abyss.core.packageregistry.md#add) and never changes.

**Parameters**

- `folder`

**Returns** Where its archive is, and whether it was written now.

**Exceptions**

- `InvalidOperationException`: Its manifest cannot be read, saying why.

### Export

```csharp
public string Export(string folder, string version)
```

Writes the package in `folder` into the registry as `version`: its manifest given that version, its archive made, and the hashes of what it now is kept beside it as its original's; where the archive is.

**Parameters**

- `folder`
- `version`

**Exceptions**

- `InvalidOperationException`: The version is none, or the registry has it already, or the package cannot be written, saying why.

### Install

```csharp
public IReadOnlyList<string> Install(string id, string version, string home)
```

Installs `version` of the package `id` into the game `home`, as its folder in the game's `packages`, with every package it needs that the game has not, each the newest version the registry has that its range takes; the ids installed, those needed first. Nothing is installed where any of them cannot be.

**Parameters**

- `id`
- `version`
- `home`

**Exceptions**

- `InvalidOperationException`: It, or a package it needs, cannot be installed, saying why.

### PlanUpdate

```csharp
public PackageUpdate PlanUpdate(string id, string version, string home)
```

What changing the game's copy of its package `id` to `version` would do: each file compared three ways - what it was installed as, what it is now, what the version has - the version's taken where only it changed a file, and a file both changed a conflict, the person's to settle; with what the version needs and what needs it.

**Parameters**

- `id`
- `version`
- `home`

**Exceptions**

- `InvalidOperationException`: The game has no such package, or the registry has not the version, or cannot read it.

A copy made here keeps no original, so each file it and the version both have, differing, is a conflict, and each it has alone is the person's.

### Update

```csharp
public UpdateDone Update(string id, string version, string home, IReadOnlySet<string> take, Action<string> putInTrash)
```

Changes the game's copy of its package `id` to `version`: each file of [`PackageRegistry.PlanUpdate`](abyss.core.packageregistry.md#planupdate) in `take` is written as the version has it, or removed where it has none (the manifest always), and the rest are left alone. The person's versions of files whose changes are overwritten go to the system's trash first, through `putInTrash`, and the version's hashes become the copy's original, so what the person kept shows as their change.

**Parameters**

- `id`
- `version`
- `home`
- `take`
- `putInTrash`

**Exceptions**

- `InvalidOperationException`: As for [`PackageRegistry.PlanUpdate`](abyss.core.packageregistry.md#planupdate), or the version needs a package the game lacks at a compatible version.
- [`PackageHeldException`](abyss.core.packageheldexception.md): A file it would change is held by another program; nothing was done.
- `IOException`: The trash refused the person's versions; nothing was done.

All of it happens, or nothing: every file it overwrites or removes is opened exclusively first, so one held by another program stops it before anything is done.
