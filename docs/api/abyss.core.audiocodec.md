# AudioCodec

Enum in `Abyss.Core`, from `Abyss.Core`.

What a clip's file is encoded as, as the inspector names it.

```csharp
public enum AudioCodec : uint
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Other` | 0 | Something else the engine reads. |
| `Pcm` | 1 | PCM, of any width. |
| `Adpcm` | 2 | ADPCM. |
| `Vorbis` | 3 | Vorbis. |
| `Mp3` | 4 | MP3. |
| `Flac` | 5 | FLAC. |
