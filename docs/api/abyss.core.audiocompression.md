# AudioCompression

Enum in `Abyss.Core`, from `Abyss.Core`.

How a sound clip is encoded as it is imported: what its import settings call its Compression Format.

```csharp
public enum AudioCompression : uint
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `AsEncoded` | 0 | As its file encodes it: not imported, played and packed as the file is. |
| `Vorbis` | 1 | Ogg Vorbis, at a quality: the smallest, decoded as it plays. |
| `Adpcm` | 2 | IMA ADPCM, four bits a sample: a quarter of PCM, and cheap to decode. |
| `Pcm` | 3 | 16-bit PCM: the largest, and nothing to decode. |
