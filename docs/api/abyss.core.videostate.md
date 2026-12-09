# VideoState

Enum in `Abyss.Core`, from `Abyss.Core`.

Whether a Video Player's video plays.

```csharp
public enum VideoState
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Stopped` | 0 | Not playing: never played, or stopped. |
| `Waiting` | 1 | Asked to play, and waiting for its video to be found and its first picture decoded. |
| `Playing` | 2 | Playing, its picture and its sound moving on. |
| `Paused` | 3 | Held where it is, its picture shown. |
| `Ended` | 4 | At its end, not looping; it shows its last picture until it plays again. |
