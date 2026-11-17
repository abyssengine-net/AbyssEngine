# AudioLoadType

Enum in `Abyss.Core`, from `Abyss.Core`.

How a clip is kept once it is loaded: what its import settings call its Load Type.

```csharp
public enum AudioLoadType : uint
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `DecompressOnLoad` | 0 | Decoded whole as it loads, so it plays at once and as often as asked, at the most memory. |
| `CompressedInMemory` | 1 | Kept as the file's bytes and decoded as each sound of it plays: less memory, more work. |
| `Streaming` | 2 | Read from its file or its pack as each sound of it plays, and kept nowhere: for music and what else is long. |
