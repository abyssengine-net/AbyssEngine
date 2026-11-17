# SheetDeclaration

Record in `Abyss.Core`, from `Abyss.Core`.

A declaration of a stylesheet's rule.

```csharp
public record SheetDeclaration
```

## Constructors

### SheetDeclaration

```csharp
public SheetDeclaration(string Name, string Value, bool Important)
```

A declaration of a stylesheet's rule.

**Parameters**

- `Name`: Its property's name, lowercase.
- `Value`: Its value as written, without `!important`.
- `Important`: Whether it is `!important`.

## Properties

### Name

```csharp
public string Name { get; init; }
```

Its property's name, lowercase.

### Value

```csharp
public string Value { get; init; }
```

Its value as written, without `!important`.

### Important

```csharp
public bool Important { get; init; }
```

Whether it is `!important`.
