# ImportedAudio

Record struct in `Abyss.Core`, from `Abyss.Core`.

What an import of a sound clip made: how long it is, how much of it there is, and what it was made from.

```csharp
public readonly record struct ImportedAudio
```

## Remarks

Laid out to match the engine's own `ImportedAudio`, thirty-two bytes.

## Constructors

### ImportedAudio

```csharp
public ImportedAudio(ulong Bytes, ulong Frames, uint SampleRate, uint Channels, uint SourceRate, uint SourceChannels)
```

What an import of a sound clip made: how long it is, how much of it there is, and what it was made from.

**Parameters**

- `Bytes`: How long the import is, in bytes.
- `Frames`: How many frames it holds: a sample of each channel.
- `SampleRate`: Its sample rate, in hertz.
- `Channels`: How many channels it has.
- `SourceRate`: The source's sample rate, in hertz.
- `SourceChannels`: How many channels the source has.

Laid out to match the engine's own `ImportedAudio`, thirty-two bytes.

## Properties

### Bytes

```csharp
public ulong Bytes { get; init; }
```

How long the import is, in bytes.

### Frames

```csharp
public ulong Frames { get; init; }
```

How many frames it holds: a sample of each channel.

### SampleRate

```csharp
public uint SampleRate { get; init; }
```

Its sample rate, in hertz.

### Channels

```csharp
public uint Channels { get; init; }
```

How many channels it has.

### SourceRate

```csharp
public uint SourceRate { get; init; }
```

The source's sample rate, in hertz.

### SourceChannels

```csharp
public uint SourceChannels { get; init; }
```

How many channels the source has.
