# PackWritten

Record in `Abyss.Core`, from `Abyss.Core`.

What writing a pack made.

```csharp
public record PackWritten
```

## Constructors

### PackWritten

```csharp
public PackWritten(int Entries, long Length, long Stored)
```

What writing a pack made.

**Parameters**

- `Entries`: How many entries it holds.
- `Length`: How many bytes they hold.
- `Stored`: How many bytes the pack is, its entries compressed.

## Properties

### Entries

```csharp
public int Entries { get; init; }
```

How many entries it holds.

### Length

```csharp
public long Length { get; init; }
```

How many bytes they hold.

### Stored

```csharp
public long Stored { get; init; }
```

How many bytes the pack is, its entries compressed.
