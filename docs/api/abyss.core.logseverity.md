# LogSeverity

Enum in `Abyss.Core`, from `Abyss.Core`.

How serious a message is.

```csharp
public enum LogSeverity
```

## Remarks

The three a log panel filters on, numbered as the engine numbers them. Bevy has two finer levels, debug and trace, which its default filter leaves out; when `RUST_LOG` lets them through they arrive as [`LogSeverity.Info`](abyss.core.logseverity.md).

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Info` | 2 | Something worth knowing. |
| `Warning` | 3 | Something that is probably not what was meant. |
| `Error` | 4 | Something that failed. |
