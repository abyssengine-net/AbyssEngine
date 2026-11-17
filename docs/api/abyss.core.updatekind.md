# UpdateKind

Enum in `Abyss.Core`, from `Abyss.Core`.

What another version of a package does to one file of a game's copy of it.

```csharp
public enum UpdateKind
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `New` | 0 | The version has it and the copy's original had not. |
| `Updated` | 1 | The version has it otherwise than the original had. |
| `Deleted` | 2 | The original had it and the version has not. |
