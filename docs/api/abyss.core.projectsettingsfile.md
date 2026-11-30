# ProjectSettingsFile

Class in `Abyss.Core`, from `Abyss.Core`.

A project's settings as their file keeps them: `{"abyssSettings": 1, "fields": {"Gravity": [0, -9.81]}}`, every field by its dotted name, each a number, or a list of numbers for one of several, as a scene keeps a component's; a fixed text as its text, and a reference to an asset as `{"guid": ..., "path": ...}`.

```csharp
public static class ProjectSettingsFile
```

## Methods

### Read

```csharp
public static (byte[] Bytes, IReadOnlyList<string> Problems) Read(SettingsType type, string? json, Func<string, AssetGuid>? idOf = null)
```

The settings' bytes, made of their file: what they start as, each field the file names written over it. A field the struct does not have is passed over, one renamed found by its old name; a file that cannot be read is what they start as, and why is said.

**Parameters**

- `type`: The settings, described.
- `json`: The file's text, or null for none, which is what they start as.
- `idOf`: What a path names, for a reference whose identity is not known; none where there is nothing to ask.

### Write

```csharp
public static string Write(SettingsType type, ReadOnlySpan<byte> bytes, Func<AssetGuid, string?>? pathOf = null)
```

The file of settings whose bytes are `bytes`: every field, in the order the struct has them.

**Parameters**

- `type`: The settings, described.
- `bytes`: Their bytes, as large as the struct.
- `pathOf`: Where an asset a reference names is, written beside its identity; none where there is nothing to ask.

### ReadValues

```csharp
public static (JsonObject Values, IReadOnlyList<string> Problems) ReadValues(SettingsType type, string? json)
```

The values of settings that are a class, made of their file: `{"abyssSettings": 1, "fields": {"Products": [{"Name": "Gems100"}]}}`, each member by its name, its lists and classes nested as JSON. Every member is there, in the order the class declares them: what the file says of it where that is a value it can hold, and otherwise what it starts as, the reason said. A member the class does not have is passed over, one renamed found by its old name; an item of a list that is no value it can hold is a new one.

**Parameters**

- `type`: The settings, described; a class's, with its [`SettingsType.Shape`](abyss.core.settingstype.md#shape).
- `json`: The file's text, or null for none, which is what they start as.

**Exceptions**

- `ArgumentException`: `type` is a struct's.

### ProblemsOf

```csharp
public static IReadOnlyList<string> ProblemsOf(SettingsType type, string? json)
```

What cannot be read of a file of settings, a struct's or a class's; empty where all of it can.

**Parameters**

- `type`: The settings, described.
- `json`: The file's text, or null for none.

### WriteValues

```csharp
public static string WriteValues(SettingsType type, JsonObject values)
```

The file of settings that are a class whose values are `values`, as [`ProjectSettingsFile.ReadValues`](abyss.core.projectsettingsfile.md#readvalues) gives them.

**Parameters**

- `type`: The settings, described; a class's.
- `values`: Their values, every member by its name.

**Exceptions**

- `ArgumentException`: `type` is a struct's.

### StartOf

```csharp
public static JsonObject StartOf(SettingsShape shape)
```

What a new one of `shape` is, its members as its file keeps them.

**Parameters**

- `shape`

### NewValueOf

```csharp
public static JsonNode? NewValueOf(SettingsMember member)
```

What a new value of `member` is, outside a list: an item a list is given.

**Parameters**

- `member`

## Constants

### CurrentVersion

```csharp
public const int CurrentVersion = 1
```

The version of the file this build writes and reads.
