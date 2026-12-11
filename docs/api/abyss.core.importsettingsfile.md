# ImportSettingsFile

Class in `Abyss.Core`, from `Abyss.Core`.

A file's importer settings as its sidecar keeps them ([`AssetDatabase.ImporterSettingsOf`](abyss.core.assetdatabase.md#importersettingsof)): their fields as a JSON object, as a project's settings file keeps a struct's.

```csharp
public static class ImportSettingsFile
```

## Methods

### Read

```csharp
public static (byte[] Bytes, IReadOnlyList<string> Problems) Read(SettingsType type, string? json, string where)
```

The settings' bytes, made of what a sidecar keeps: what they start as, each field it names written over them. What cannot be read is said, and left as it starts.

**Parameters**

- `type`: The settings' struct, described.
- `json`: What the sidecar keeps, a JSON object; null for nothing set.
- `where`: The file, for what is said.

### Write

```csharp
public static string? Write(SettingsType type, ReadOnlySpan<byte> bytes)
```

What a sidecar keeps of settings whose bytes are `bytes`: every field, as a JSON object; null where they are as they start.

**Parameters**

- `type`: The settings' struct, described.
- `bytes`: Their bytes, as long as the struct.
