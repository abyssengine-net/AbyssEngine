# UiElementClasses

Record in `Abyss.Core`, from `Abyss.Core`.

An element of a document and its classes, as its Inspector lists them.

```csharp
public record UiElementClasses
```

## Constructors

### UiElementClasses

```csharp
public UiElementClasses(string Name, int Depth, string Classes)
```

An element of a document and its classes, as its Inspector lists them.

**Parameters**

- `Name`: Its name; empty for one with none.
- `Depth`: How deep it is under the document's top: zero for the top.
- `Classes`: Its classes, apart by spaces; empty for none.

## Properties

### Name

```csharp
public string Name { get; init; }
```

Its name; empty for one with none.

### Depth

```csharp
public int Depth { get; init; }
```

How deep it is under the document's top: zero for the top.

### Classes

```csharp
public string Classes { get; init; }
```

Its classes, apart by spaces; empty for none.
