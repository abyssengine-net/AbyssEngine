# Preferences

Class in `Abyss.Core`, from `Abyss.Core`.

A player's own data (the settings a game keeps for its player, rebound keys, later saves) in a folder of theirs: [`World.Preferences`](abyss.core.world.md#preferences).

```csharp
public sealed class Preferences
```

## Remarks

The engine chooses the folder, the same for every game on a platform: on Windows `%LOCALAPPDATA%\Company\Product`, from Project Settings' Player, which a standalone game gets at startup. The editor keeps a game it plays apart, in the project's `cache/preferences`, so testing changes nothing for a player of the built game.

A file is never half written: it is written beside itself and moved over the old one once complete, so a game that stops while saving leaves the previous file.

Typed settings, a game class marked [`PreferencesAttribute`](abyss.core.preferencesattribute.md), are loaded ([`Preferences.Load`](abyss.core.preferences.md#loadt)) and saved ([`Preferences.Save`](abyss.core.preferences.md#savet)) whole, with no keys typed anywhere; anything else is a file with a name the game chooses, read and written as bytes or text. A class marked [`PreferencesAttribute.Protected`](abyss.core.preferencesattribute.md#protected) is kept encrypted, with a key the platform keeps safe where it can ([`Preferences.IsProtected`](abyss.core.preferences.md#isprotected)).

Each package's files are kept under [`Preferences.PackagesFolder`](abyss.core.preferences.md#packagesfolder), in a folder named by its id: its typed settings are filed there by the build, and a package keeps its other files there too.

## Properties

### Folder

```csharp
public string? Folder { get; }
```

The folder the player's data is kept in, or null where none was said.

### IsProtected

```csharp
public bool IsProtected { get; }
```

Whether the platform keeps the player's [`PreferencesAttribute.Protected`](abyss.core.preferencesattribute.md#protected) classes safe: true for a game on its own on Windows, macOS, iOS and Android, where only the player's account on their device reads them; false on Linux, in a browser and in the editor, where their key is kept in the player's folder. A browser's page keeps it encrypted with a key of its own whose bytes no script can read, though a script on the page could still use it.

**Exceptions**

- `AbyssException`: No folder was said, or the platform will not write the key.

## Methods

### InProject

```csharp
public static string InProject(string project)
```

Where the editor keeps the player's data of the game in `project`: its cache's [`Preferences.CacheFolder`](abyss.core.preferences.md#cachefolder).

**Parameters**

- `project`

### UseFolder

```csharp
public void UseFolder(string? folder)
```

Keeps the player's data in `folder`, or nowhere: what the editor says of a game it plays. The keys each player rebound there are read back at once.

**Parameters**

- `folder`

### UseGame

```csharp
public void UseGame(string company, string product)
```

Keeps the player's data where a game called `product`, made by `company`, keeps it on this platform: what a game on its own says as it starts. The keys each player rebound there are read back at once.

**Parameters**

- `company`
- `product`

**Exceptions**

- `AbyssException`: The platform says nowhere.

### Read

```csharp
public byte[]? Read(string name)
```

The player's file `name`, or null where there is none.

**Parameters**

- `name`

**Exceptions**

- `AbyssException`: No folder was said, the name is no file under it, or the platform will not read it.
- `ArgumentException`: The name has a null character in it, where the engine would read it as ending.

### ReadText

```csharp
public string? ReadText(string name)
```

The player's file `name` as UTF-8 text, or null where there is none.

**Parameters**

- `name`

**Exceptions**

- `AbyssException`: As [`Preferences.Read`](abyss.core.preferences.md#read).

### Write

```csharp
public void Write(string name, ReadOnlySpan<byte> bytes)
```

Writes `bytes` as the player's file `name`, whole or not at all, making the folders it is in.

**Parameters**

- `name`
- `bytes`

**Exceptions**

- `AbyssException`: No folder was said, the name is no file under it, or the platform will not write it.
- `ArgumentException`: The name has a null character in it, where the engine would read it as ending.

### WriteText

```csharp
public void WriteText(string name, string text)
```

Writes `text` as UTF-8 as the player's file `name`.

**Parameters**

- `name`
- `text`

**Exceptions**

- `AbyssException`: As [`Write`](abyss.core.preferences.md#write).

### Delete

```csharp
public bool Delete(string name)
```

Deletes the player's file `name`.

**Parameters**

- `name`

**Returns** Whether there was one.

**Exceptions**

- `AbyssException`: No folder was said, the name is no file under it, or the platform will not delete it.
- `ArgumentException`: The name has a null character in it, where the engine would read it as ending.

### Load\<T\>

```csharp
public T Load<T>() where T : class, IPreferences, new()
```

The player's `T` as last saved, what the class starts with where it has never been, or a file that cannot be read says so in the log.

**Type parameters**

- `T`

**Exceptions**

- `AbyssException`: No folder was said, or the platform will not read it.

### Save\<T\>

```csharp
public void Save<T>(T preferences) where T : class, IPreferences
```

Keeps `preferences` as the player's `T`, whole or not at all.

**Type parameters**

- `T`

**Parameters**

- `preferences`

**Exceptions**

- `AbyssException`: No folder was said, or the platform will not write it.

### Forget\<T\>

```csharp
public bool Forget<T>() where T : class, IPreferences
```

Forgets the player's `T`, so the next [`Preferences.Load`](abyss.core.preferences.md#loadt) has what the class starts with.

**Type parameters**

- `T`

**Returns** Whether there was one saved.

### Use\<T\>

```csharp
public T Use<T>() where T : class, IPreferences, new()
```

The one `T` the game shares as it plays, read from the player's file the first time it is asked for: what every element bound to it is bound to. It is saved where it says otherwise than its file - as an element bound to it is let go of (a slider let go, a toggle turned, a name typed), by [`Preferences.SaveUsed`](abyss.core.preferences.md#saveused), and as the game stops - and let go of then, so the next game reads it afresh.

**Type parameters**

- `T`

**Exceptions**

- `AbyssException`: As [`Preferences.Load`](abyss.core.preferences.md#loadt).

### SaveUsed

```csharp
public int SaveUsed()
```

Saves each of what [`Preferences.Use`](abyss.core.preferences.md#uset) gave that says otherwise than its file now: how many it saved.

**Exceptions**

- `AbyssException`: As [`Preferences.Save`](abyss.core.preferences.md#savet).

### ToJson

```csharp
public static string ToJson(IPreferencesData preferences)
```

What `preferences` is kept as.

**Parameters**

- `preferences`

## Constants

### InputBindingsName

```csharp
public const string InputBindingsName = "input-bindings"
```

The engine's own file of each player's rebound keys; no class of a game's may be called it.

### PackagesFolder

```csharp
public const string PackagesFolder = "packages"
```

The folder each package's own files are kept in, under one named by its id: `packages/acme.inventory/settings.json`; no class of a game's is kept in it.

### CurrentVersion

```csharp
public const int CurrentVersion = 1
```

The version of a typed file this build writes and reads.

### CacheFolder

```csharp
public const string CacheFolder = "preferences"
```

The folder of a project's cache the editor keeps a game's player's data in, apart from the built game's.

### ProtectedExtension

```csharp
public const string ProtectedExtension = ".protected"
```

What a protected class's file is called after its name: `auth.protected`.

### ProtectedKeyName

```csharp
public const string ProtectedKeyName = ".protected-key"
```

The engine's own file in the player's folder its protected classes' key is kept in, where the platform keeps it there.
