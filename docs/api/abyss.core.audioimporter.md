# AudioImporter

Class in `Abyss.Core`, from `Abyss.Core`.

The engine's sound clip importer: a clip's file read whole, optionally mixed to mono and downsampled, and written again as Ogg Vorbis, IMA ADPCM or 16-bit PCM; see `abyss_core::audio::import`.

```csharp
public static class AudioImporter
```

## Remarks

It writes into the project's cache beside textures and models (`cache/audio/2c/2c41....ogg`, or `.wav`), named by the clip's identity, so a renamed or moved clip keeps its import. The editor imports in the background and tells the world ([`World.UseImportedAudio`](abyss.core.world.md#useimportedaudio)), and a game played from its folders reads the imports the editor made ([`AudioImporter.UseCache`](abyss.core.audioimporter.md#usecache)). A clip set to As Encoded is not imported: it is played and packed as its file is.

## Properties

### Version

```csharp
public static uint Version { get; }
```

The importer's version: an import made by another is made again.

## Methods

### ArtifactOf

```csharp
public static string ArtifactOf(string cache, AssetGuid id, AudioCompression compression)
```

Where a clip's import is kept in a cache: `audio/b6/<id>.ogg` for Vorbis, `.wav` for ADPCM and PCM.

**Parameters**

- `cache`: The cache folder, its whole path.
- `id`: The clip's identity.
- `compression`: How it is encoded, which its extension says.

### UseCache

```csharp
public static IReadOnlyList<string> UseCache(World world, AssetDatabase database, string cache)
```

Tells `world` of every clip under `database`'s root that is imported and that `cache` holds the import of: what a game played from its folders plays them from, the imports the editor made.

**Parameters**

- `world`: The world to tell.
- `database`: What every file under the asset root is called, and its settings.
- `cache`: The cache the imports are in, its whole path.

**Returns** What could not be used, in words: each clip with no import there, which is played as its file encodes it.
