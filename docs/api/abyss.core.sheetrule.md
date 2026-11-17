# SheetRule

Record in `Abyss.Core`, from `Abyss.Core`.

A rule of a stylesheet, as the Style Sheets panel lists it.

```csharp
public record SheetRule
```

## Constructors

### SheetRule

```csharp
public SheetRule(string Selector, SheetRuleKind Kind, int Depth, int Line, bool Valid, IReadOnlyList<SheetDeclaration> Declarations)
```

A rule of a stylesheet, as the Style Sheets panel lists it.

**Parameters**

- `Selector`: Its selector as written, or a group's or another at-rule's with its name.
- `Kind`: What it is.
- `Depth`: How many groups and rules it is in.
- `Line`: The line its selector is on, from one.
- `Valid`: Whether bevy\_flair reads its selector; one it refuses is skipped as the sheet is read.
- `Declarations`: Its own declarations, in order.

## Properties

### Selector

```csharp
public string Selector { get; init; }
```

Its selector as written, or a group's or another at-rule's with its name.

### Kind

```csharp
public SheetRuleKind Kind { get; init; }
```

What it is.

### Depth

```csharp
public int Depth { get; init; }
```

How many groups and rules it is in.

### Line

```csharp
public int Line { get; init; }
```

The line its selector is on, from one.

### Valid

```csharp
public bool Valid { get; init; }
```

Whether bevy\_flair reads its selector; one it refuses is skipped as the sheet is read.

### Declarations

```csharp
public IReadOnlyList<SheetDeclaration> Declarations { get; init; }
```

Its own declarations, in order.
