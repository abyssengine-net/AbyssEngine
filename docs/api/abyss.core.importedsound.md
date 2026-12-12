# ImportedSound

Class in `Abyss.Core`, from `Abyss.Core`.

A sound an importer makes ([`ImportContext.AddSound`](abyss.core.importcontext.md#addsound)): its samples, or a sound file it read, and how it is kept - as it is, or encoded as a sound file's import settings encode one - and how it is played.

```csharp
public sealed class ImportedSound
```

## Remarks

Its settings are the importer's: the Inspector shows them and has none of its own, so one an artist should choose belongs in the importer's settings struct ([`ImportSettingsAttribute`](abyss.core.importsettingsattribute.md)).

## Constructors

### ImportedSound

```csharp
public ImportedSound(int sampleRate, int channels, float[] samples)
```

A sound of `samples`, `channels` of them a frame, `sampleRate` frames a second.

**Parameters**

- `sampleRate`: How many frames a second, in hertz: 44100.
- `channels`: How many channels: 1, or 2 for left and right.
- `samples`: Its samples from -1 to 1, a frame's channels side by side: left, right, left...

**Exceptions**

- `ArgumentException`: No samples, a rate or a count of channels it cannot be, or samples that are not whole frames.

## Properties

### SampleRate

```csharp
public int SampleRate { get; }
```

How many frames a second; zero for a sound read from a file.

### Channels

```csharp
public int Channels { get; }
```

How many channels; zero for a sound read from a file.

### Samples

```csharp
public float[] Samples { get; }
```

Its samples, as [`ImportedSound`](abyss.core.importedsound.md#importedsound) takes them; empty for a sound read from a file.

### LoadType

```csharp
public AudioLoadType LoadType { get; set; }
```

How it is kept once loaded: decoded whole, kept encoded, or streamed.

### Compression

```csharp
public AudioCompression Compression { get; set; }
```

How it is encoded as it is imported; As Encoded keeps a file as it is, and samples as 16-bit PCM.

### Quality

```csharp
public int Quality { get; set; }
```

Vorbis's quality, from 1 to 100; read for Vorbis alone.

**Exceptions**

- `ArgumentOutOfRangeException`: Set to less than 1 or more than 100.

## Methods

### Read

```csharp
public static ImportedSound Read(string fullPath)
```

The sound in the file at `fullPath`, one the engine plays: a WAV, an Ogg Vorbis, an MP3 or a FLAC. Read as the import ends, so it is read beside the file with [`ImportContext.Beside`](abyss.core.importcontext.md#beside) to be imported again when it changes.

**Parameters**

- `fullPath`

**Exceptions**

- `ArgumentException`: It is no sound file the engine plays.
- `FileNotFoundException`: It is not there.

## Constants

### MostChannels

```csharp
public const int MostChannels = 2
```

The most channels a sound has: two, as the engine plays them.
