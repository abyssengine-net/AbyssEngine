# TextImportAs

Enum in `Abyss.Core`, from `Abyss.Core`.

What a text file is imported as: nothing a game reads, or the license of what it is beside.

```csharp
public enum TextImportAs
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `None` | 0 | Nothing: a note the project keeps, which a build leaves out. |
| `License` | 1 | A license, whose text a build writes into the notices beside the game. |
