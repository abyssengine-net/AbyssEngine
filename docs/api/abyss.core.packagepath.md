# PackagePath

Class in `Abyss.Core`, from `Abyss.Core`.

How a path names a file of a package's: its id, `://`, and its path under the package's own `assets` - `acme.physics://models/rock.glb` - or, for a shader, under its own `shaders`. A path with no id is the game's own.

```csharp
public static class PackagePath
```

## Methods

### IsId

```csharp
public static bool IsId(string? id)
```

Whether `id` is a package's id: two or more words joined by dots - a publisher's, then the package's own, `acme.physics` - each of lowercase letters, digits and `-`, starting with a letter. The engine refuses any other.

**Parameters**

- `id`

### Split

```csharp
public static (string? Package, string Inside) Split(string path)
```

The package a path names a file of, and the path in it; a null package for one of the game's own.

**Parameters**

- `path`

### Join

```csharp
public static string Join(string? package, string rest)
```

The path `rest` in the package `package`, or the game's own for none.

**Parameters**

- `package`
- `rest`

### ShaderNamed

```csharp
public static string ShaderNamed(string shader)
```

What a shader is named by beside the assets, from its path in its `shaders` folder: `shaders/glow.wesl` for the game's `glow.wesl`, `acme.physics://shaders/noise.wesl` for a package's `acme.physics://noise.wesl` - as a material file and a pack name it.

**Parameters**

- `shader`

### ShaderIn

```csharp
public static string? ShaderIn(string name)
```

The path in its `shaders` folder of the shader `name` names beside the assets - the other way from [`PackagePath.ShaderNamed`](abyss.core.packagepath.md#shadernamed) - or null where it names no file of a `shaders` folder.

**Parameters**

- `name`

### IsDocs

```csharp
public static bool IsDocs(string path)
```

Whether `path`, a path in a package with forward slashes, is in its [`PackagePath.Docs`](abyss.core.packagepath.md#docs).

**Parameters**

- `path`

## Fields

### Folders

```csharp
public static readonly IReadOnlyList<string> Folders
```

The folders of a package that it carries whole, into a game's copy too: its Rust a crate in [`PackagePath.Rust`](abyss.core.packagepath.md#rust), as source, its native libraries built for each platform in [`PackagePath.Native`](abyss.core.packagepath.md#native), its scripts for a web game's page in [`PackagePath.Web`](abyss.core.packagepath.md#web), its Java for Android in [`PackagePath.Android`](abyss.core.packagepath.md#android), and its Swift for iOS in [`PackagePath.IOS`](abyss.core.packagepath.md#ios). Its [`PackagePath.Docs`](abyss.core.packagepath.md#docs) are carried by its archive alone.

## Constants

### Separator

```csharp
public const string Separator = "://"
```

What comes between a package's id and the path in it.

### Docs

```csharp
public const string Docs = "docs"
```

The folder of the pictures a package's README shows, by paths relative to it (`docs/overview.png`): its archive carries it, and the Package Manager and the website show it, but a game's copy of the package leaves it out, as nothing in a game uses it.

### IOS

```csharp
public const string IOS = "ios"
```

The folder of a package's iOS code - its Swift in `swift/` - which a build for iOS compiles as one Swift module and links into the app, with the system frameworks its manifest names.

### Android

```csharp
public const string Android = "android"
```

The folder of a package's Android code - its Java in `java/`, an `AndroidManifest.xml` merged into the app's, resources in `res/` and libraries in `libs/` - which a build for Android makes a module of the app of, with the Maven libraries its manifest names.

### Web

```csharp
public const string Web = "web"
```

The folder of a package's scripts for a web game's page, which its `[JSImport]` methods call: a web build puts them in packages/\<id\> beside the page, apart from the game's own.

### Rust

```csharp
public const string Rust = "rust"
```

The folder of a package's Rust, a crate, which the game's build links into the game's library.

### Native

```csharp
public const string Native = "native"
```

The folder of a package's native libraries, a folder each by the runtime they are built for - `native/win-x64/box2d.dll`, `native/linux-x64/libbox2d.so` - which the game's build puts beside the game for the machine's own, and its C\# calls by name; with the licenses of what they are built from, anywhere in it, which a built game's notices carry.
