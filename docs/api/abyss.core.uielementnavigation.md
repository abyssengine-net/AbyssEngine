# UiElementNavigation

Record in `Abyss.Core`, from `Abyss.Core`.

An element of a document that can have focus, and how focus comes to it and goes from it, as its Inspector lists them.

```csharp
public record UiElementNavigation
```

## Constructors

### UiElementNavigation

```csharp
public UiElementNavigation(int Index, ulong Id, string Name, int Depth, bool First, ulong Up, ulong Down, ulong Left, ulong Right)
```

An element of a document that can have focus, and how focus comes to it and goes from it, as its Inspector lists them.

**Parameters**

- `Index`: Where it is among the document's elements.
- `Id`: Its id in the document, which a direction to it names.
- `Name`: Its name; empty for one with none.
- `Depth`: How deep it is under the document's top: zero for the top.
- `First`: Whether it has focus first, as its document is shown.
- `Up`: The element Up goes to from it, by its id; 0 where the guess from where elements are drawn decides.
- `Down`: The element Down goes to.
- `Left`: The element Left goes to.
- `Right`: The element Right goes to.

## Properties

### Index

```csharp
public int Index { get; init; }
```

Where it is among the document's elements.

### Id

```csharp
public ulong Id { get; init; }
```

Its id in the document, which a direction to it names.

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

### First

```csharp
public bool First { get; init; }
```

Whether it has focus first, as its document is shown.

### Up

```csharp
public ulong Up { get; init; }
```

The element Up goes to from it, by its id; 0 where the guess from where elements are drawn decides.

### Down

```csharp
public ulong Down { get; init; }
```

The element Down goes to.

### Left

```csharp
public ulong Left { get; init; }
```

The element Left goes to.

### Right

```csharp
public ulong Right { get; init; }
```

The element Right goes to.

## Methods

### Toward

```csharp
public ulong Toward(UiDirection direction)
```

The element `direction` goes to from it, by its id; 0 for the guess.

**Parameters**

- `direction`
