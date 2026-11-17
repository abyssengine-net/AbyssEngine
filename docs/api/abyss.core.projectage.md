# ProjectAge

Enum in `Abyss.Core`, from `Abyss.Core`.

How a project's stamp compares with the editor opening it.

```csharp
public enum ProjectAge
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Same` | 0 | Made with this engine. |
| `Unstamped` | 1 | Never stamped: a project from before stamps, or a new one. |
| `Older` | 2 | Made with an older engine, whose files this one reads and writes in its own form as they are saved. |
| `Newer` | 3 | Made with a newer engine, which may have written what this one does not know. |
