# RecordingState

Enum in `Abyss.Core`, from `Abyss.Core`.

Whether a video is being recorded. Mirrors `abyss_core::record::State`.

```csharp
public enum RecordingState : uint
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Idle` | 0 | None. |
| `Recording` | 1 | Pictures being kept. |
| `Finishing` | 2 | Stopped, its last pictures on their way and its file being written. |
