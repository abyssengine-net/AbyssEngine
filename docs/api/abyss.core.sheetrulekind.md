# SheetRuleKind

Enum in `Abyss.Core`, from `Abyss.Core`.

What a rule of a stylesheet is.

```csharp
public enum SheetRuleKind
```

## Values

| Name | Value | Description |
| --- | --- | --- |
| `Rule` | 0 | A selector and a block of declarations. |
| `Group` | 1 | `@media` or `@layer`: the rules in it follow it, a step in. |
| `Other` | 2 | What is edited in the sheet's text alone: `@import`, `@font-face`, `@keyframes`. |
