# PackageBump

Enum in `Abyss.Core`, from `Abyss.Core`.

Which part of a version [`PackageVersion.Next`](abyss.core.packageversion.md#next) raises.

```csharp
public enum PackageBump
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Patch` | 0 | A fix: `1.2.0` to `1.2.1`. |
| `Minor` | 1 | Something added: `1.2.0` to `1.3.0`. |
| `Major` | 2 | Something that breaks what used it: `1.2.0` to `2.0.0`. |
