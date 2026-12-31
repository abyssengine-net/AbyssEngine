# PreferencesAttribute

Class in `Abyss.Core`, from `Abyss.Core`.

Marks a partial class as a player's preferences: what [`Preferences.Save`](abyss.core.preferences.md#savet) keeps and [`Preferences.Load`](abyss.core.preferences.md#loadt) reads back, as `name.json` in the player's folder.

```csharp
public sealed class PreferencesAttribute : Attribute
```

## Remarks

The source generator writes its serializer, so nothing relies on reflection, which an ahead-of-time compiled game lacks. Public fields, and properties with a getter and a setter, are kept if they are numbers, `bool`, `string`, enums, `Vector2` to `Vector4`, `Quaternion`, `Color`, arrays and lists of those, or other classes marked [`PreferencesAttribute`](abyss.core.preferencesattribute.md); anything else is not kept, and the build warns where it is declared (`ABYSS020`).

A file written before the class changed still reads: a member the file lacks keeps its initial value, and one the class no longer has is skipped. A renamed member keeps its value if it names its old name with [`FormerlySerializedAsAttribute`](abyss.core.formerlyserializedasattribute.md).

The name is the file's, and stays when the class is renamed: `graphics` is `graphics.json`. A package's is kept in a folder of its own, under [`Preferences.PackagesFolder`](abyss.core.preferences.md#packagesfolder): Acme Inventory's `settings` is `packages/acme.inventory/settings.json`, apart from the game's `settings.json`. A class stored only inside another needs none.

A class of the player's private settings - an account's sign-in, a token - is marked [`PreferencesAttribute.Protected`](abyss.core.preferencesattribute.md#protected): kept encrypted, as `name.protected`, with a key the platform keeps safe, and read, saved and shared as any other.

## Constructors

### PreferencesAttribute

```csharp
public PreferencesAttribute()
```

A class kept only inside another's.

### PreferencesAttribute

```csharp
public PreferencesAttribute(string name)
```

A class kept as `name.json`.

**Parameters**

- `name`: The file's name, without `.json`: a path under the player's folder, its parts joined by `/`.

## Properties

### Name

```csharp
public string? Name { get; }
```

The file's name, without `.json`; null for a class kept only inside another's.

### Protected

```csharp
public bool Protected { get; set; }
```

Whether the class is the player's private settings, kept encrypted with a key the platform keeps safe - DPAPI on Windows, the Keychain on macOS and iOS, the keystore on Android - so only the player's own account on that device reads them. Where the platform has no such place, a Linux and a browser, the key is kept in the player's folder, which a browser's page keeps encrypted with a key of its own whose bytes no script can read; [`Preferences.IsProtected`](abyss.core.preferences.md#isprotected) says which. Only a class kept as a file of its own.
