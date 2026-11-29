# GamePackages

Class in `Abyss.Core`, from `Abyss.Core`.

A game's packages, removed: what uses one, and taking it out of the game.

```csharp
public static class GamePackages
```

## Methods

### UsersOf

```csharp
public static PackageUsers UsersOf(string home, string id)
```

What in the game `home` uses its package `id`: each file outside it that names one of its files, by path or by identity, or one of its components, by its full name; each other package that needs it; each script that names its namespace; and each crate whose manifest names its crate.

**Parameters**

- `home`
- `id`

**Exceptions**

- `InvalidOperationException`: The game has no package `id`.

Read as text: the game's `assets`, `shaders`, `settings` and C\#, and every other package's. A scene names a package's model by `acme.demo://models/rock.gltf` and its identity, and its component by `Acme.Demo.Spin`. A comment naming the namespace counts too, as only a build could tell it from a `using`.

### Remove

```csharp
public static void Remove(string home, string id, Action<string> putInTrash)
```

Removes the package `id` from the game at `home`: its folder goes to the system's trash through `putInTrash`, and its project's build files are deleted from the game's `obj`. All of it goes, or none.

**Parameters**

- `home`
- `id`
- `putInTrash`

**Exceptions**

- `InvalidOperationException`: The game has no package `id`.
- [`PackageHeldException`](abyss.core.packageheldexception.md): A file or folder of it could not be released; nothing changed.
- `IOException`: The trash refused it; nothing changed.

Moving a folder to the trash fails while another program has anything in it open, as a code editor with the solution open watches each package's scripts. So the folder is copied, the copy goes to the trash, and the folder is deleted in place, which a watcher does not prevent. A file that cannot be deleted (open without sharing) stops it, and what was deleted is restored. The build files are deleted as far as possible, since nothing reads them once the package is gone.

### In

```csharp
public static IReadOnlyList<InstalledPackage> In(string home, Action<string>? refused = null)
```

Every package in the game `home`, by id; a folder that is not one - no manifest, one that cannot be read, or one whose id is not the folder's name - is told to `refused`, saying why, and left out.

**Parameters**

- `home`: The game's folder, the one its `assets` are in.
- `refused`: Told of each folder left out.

### PutInto

```csharp
public static IReadOnlyList<InstalledPackage> PutInto(World world, string home, Action<string>? refused = null)
```

Puts every package in the game `home` into `world`, so a path in one is read from its folder, telling `refused` of each folder left out; what was put in.

**Parameters**

- `world`
- `home`
- `refused`

## Constants

### FolderName

```csharp
public const string FolderName = "packages"
```

The folder a game keeps its packages in, beside its `assets`.
