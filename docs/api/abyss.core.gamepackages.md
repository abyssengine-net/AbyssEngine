# GamePackages

Class in `Abyss.Core`, from `Abyss.Core`.

The packages a game has: each a folder under its `packages` folder, named by the package's id.

```csharp
public static class GamePackages
```

## Methods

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
