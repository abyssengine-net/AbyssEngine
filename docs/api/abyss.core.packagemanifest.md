# PackageManifest

Class in `Abyss.Core`, from `Abyss.Core`.

What a package says about itself in the `package.json` at the top of its folder: its id and version, author and license, the engine it targets and the packages it depends on.

```csharp
public sealed class PackageManifest
```

## Remarks

Since `package.json` is a common file name, a package's says `"abyssPackage": 1`, as every engine file declares what it is, and a file without it is not taken for a package. A dependency's range (`^1.2.0`, `~1.2.0` or `1.2.0`) is read as [`PackageVersion.Satisfies`](abyss.core.packageversion.md#satisfies) reads one, and installing a package installs the newest registry version that satisfies it; [`PackageManifest.Engine`](abyss.core.packagemanifest.md#engine) is kept as written.

## Properties

### Id

```csharp
public required string Id { get; init; }
```

The package's id, which names its folder and its files' paths; see [`PackagePath.IsId`](abyss.core.packagepath.md#isid).

### DisplayName

```csharp
public required string DisplayName { get; init; }
```

What a person reads it as; its id where it gives none.

### Namespace

```csharp
public string Namespace { get; init; }
```

The namespace its C\# is in, which its project builds it in and its types are held to: what it says, or what its id spells where it says nothing; see [`PackageManifest.NamespaceOf`](abyss.core.packagemanifest.md#namespaceof).

### Version

```csharp
public required string Version { get; init; }
```

Its version, as `major.minor.patch`, with a pre-release after `-` if it is one.

### Description

```csharp
public string? Description { get; init; }
```

One plain line on what it is: what lists, the store's cards and its search show, which take [`PackageManifest.DescriptionMaxLength`](abyss.core.packagemanifest.md#descriptionmaxlength) characters at most. Its README.md says the rest.

### Author

```csharp
public PackageAuthor? Author { get; init; }
```

Who made it.

### Copyright

```csharp
public string? Copyright { get; init; }
```

Whose it is: `© 2026 Acme Games`.

### License

```csharp
public string? License { get; init; }
```

What may be done with it: an SPDX name - `MIT`, `Apache-2.0` - or `Proprietary`.

### Engine

```csharp
public string? Engine { get; init; }
```

The engine versions it is made for, as a range: `^0.1`.

### Dependencies

```csharp
public IReadOnlyDictionary<string, string> Dependencies { get; init; }
```

The other packages it needs, each by its id and the range of its versions that will do.

### NuGet

```csharp
public IReadOnlyDictionary<string, string> NuGet { get; init; }
```

The NuGet packages its code uses, each by its id and the one version it is built with, which its project references: `"nuget": { "Newtonsoft.Json": "13.0.3" }`; see [`PackageManifest.IsNuGetVersion`](abyss.core.packagemanifest.md#isnugetversion).

### Native

```csharp
public IReadOnlyList<PackageNativeSource> Native { get; init; }
```

What the libraries in its native folder ([`PackagePath.Native`](abyss.core.packagepath.md#native)) are built from, each as the notices beside a built game name it: `"native": [{ "name": "Box2D", "version": "3.1.1", "license": "MIT", "url": "https://box2d.org", "licenseFile": "native/LICENSE-Box2D.txt" }]`.

### Category

```csharp
public string? Category { get; init; }
```

The store's category it is listed in, by its id: `tools/physics`, `3d/props`, `2d/fonts`. The store keeps the list, and refuses a package naming one not in it.

### Keywords

```csharp
public IReadOnlyList<string> Keywords { get; init; }
```

Words it is found by.

### Platforms

```csharp
public IReadOnlyList<string> Platforms { get; init; }
```

The platforms it is built into games for, each as [`PackageManifest.PlatformNames`](abyss.core.packagemanifest.md#platformnames) names it - a store's package for its platform alone, `["android"]` - and empty for every platform.

### Exclusive

```csharp
public string? Exclusive { get; init; }
```

What it is one of, of which a build takes one alone - `purchases-store`, as each store's package is - or null where any number of its kind go together.

### PlatformNames

```csharp
public static IReadOnlyList<string> PlatformNames { get; }
```

The names [`PackageManifest.Platforms`](abyss.core.packagemanifest.md#platforms) takes: `windows`, `linux`, `macos`, `web`, `android`, `ios`.

### Documentation

```csharp
public string? Documentation { get; init; }
```

Where it is documented.

## Methods

### IsFor

```csharp
public bool IsFor(string platform)
```

Whether it is built into a game for `platform`, one of [`PackageManifest.PlatformNames`](abyss.core.packagemanifest.md#platformnames).

**Parameters**

- `platform`

### Read

```csharp
public static PackageManifest Read(string folder)
```

The manifest of the package in `folder`.

**Parameters**

- `folder`

**Exceptions**

- `FormatException`: There is no manifest, or it is not one this build reads, saying why.
- `IOException`: The file is there and cannot be read.

### Parse

```csharp
public static PackageManifest Parse(string json)
```

A manifest from its text.

**Parameters**

- `json`

**Exceptions**

- `FormatException`: It is not a manifest this build reads, saying why.

### IsExclusive

```csharp
public static bool IsExclusive(string? label)
```

Whether `label` can be an [`PackageManifest.Exclusive`](abyss.core.packagemanifest.md#exclusive): a lowercase letter, then lowercase letters, digits and hyphens.

**Parameters**

- `label`

### IsVersion

```csharp
public static bool IsVersion(string? version)
```

Whether `version` is one the registry takes: three numbers, `major.minor.patch`, and a pre-release after `-` if it has one, its words letters, digits and hyphens; no number with a leading zero, no build after `+`, 64 characters at most.

**Parameters**

- `version`

### IsNuGetId

```csharp
public static bool IsNuGetId(string? id)
```

Whether `id` is a NuGet package's id: letters, digits, underscores, dots and hyphens, a letter, a digit or an underscore first, a hundred at most.

**Parameters**

- `id`

### IsNuGetVersion

```csharp
public static bool IsNuGetVersion(string? version)
```

Whether `version` is one exact version as NuGet writes it: two to four numbers, then a pre-release after `-` and build metadata after `+`, if any - `13.0.3`, `2.0.0-beta.1` - and no range, `[1.0,2.0)`, nor a floating one, `13.*`.

**Parameters**

- `version`

### NamespaceOf

```csharp
public static string NamespaceOf(string id)
```

The namespace a package's id spells, where its manifest names none: each word's parts between hyphens capitalized and joined, `acme.fx-pack` is `Acme.FxPack`. As the project the engine writes for a package spells it (`dotnet/build/AbyssWritePackageProjects.cs`).

**Parameters**

- `id`: A package's id; see [`PackagePath.IsId`](abyss.core.packagepath.md#isid).

### IsNamespace

```csharp
public static bool IsNamespace(string name)
```

Whether a name is a C\# namespace: dotted identifiers, each a letter or an underscore first.

**Parameters**

- `name`

## Constants

### CurrentVersion

```csharp
public const int CurrentVersion = 1
```

The version of the file this build writes and reads.

### FileName

```csharp
public const string FileName = "package.json"
```

The file's name, at the top of a package's folder.

### DescriptionMaxLength

```csharp
public const int DescriptionMaxLength = 200
```

The characters the store takes a [`PackageManifest.Description`](abyss.core.packagemanifest.md#description) of at most, on one line.
