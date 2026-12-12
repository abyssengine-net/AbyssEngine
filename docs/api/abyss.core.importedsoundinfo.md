# ImportedSoundInfo

Record in `Abyss.Core`, from `Abyss.Core`.

What the editor keeps of a sound an importer made, beside it in the cache: how long it is, its rate and channels, and how it is kept and played - what the world is told, the Inspector shows and a build packs it with.

```csharp
public record ImportedSoundInfo
```

## Constructors

### ImportedSoundInfo

```csharp
public ImportedSoundInfo(ulong Frames, uint SampleRate, uint Channels, AudioLoadType LoadType, AudioCompression Compression)
```

What the editor keeps of a sound an importer made, beside it in the cache: how long it is, its rate and channels, and how it is kept and played - what the world is told, the Inspector shows and a build packs it with.

**Parameters**

- `Frames`: How many frames it holds: a sample of each channel.
- `SampleRate`: How many frames a second, in hertz.
- `Channels`: How many channels.
- `LoadType`: How it is kept once loaded.
- `Compression`: How it was encoded as it was imported.

## Properties

### Frames

```csharp
public ulong Frames { get; init; }
```

How many frames it holds: a sample of each channel.

### SampleRate

```csharp
public uint SampleRate { get; init; }
```

How many frames a second, in hertz.

### Channels

```csharp
public uint Channels { get; init; }
```

How many channels.

### LoadType

```csharp
public AudioLoadType LoadType { get; init; }
```

How it is kept once loaded.

### Compression

```csharp
public AudioCompression Compression { get; init; }
```

How it was encoded as it was imported.

### Length

```csharp
public TimeSpan Length { get; }
```

How long it plays.

### Settings

```csharp
public AudioSettings Settings { get; }
```

What the engine plays it with.

## Methods

### ToJson

```csharp
public string ToJson()
```

It as JSON, as [`ImportedSoundInfo.Read`](abyss.core.importedsoundinfo.md#read) reads it.

### Read

```csharp
public static ImportedSoundInfo? Read(string json)
```

What [`ImportedSoundInfo.ToJson`](abyss.core.importedsoundinfo.md#tojson) wrote, or null where `json` is not that.

**Parameters**

- `json`
