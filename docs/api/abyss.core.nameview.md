# NameView

Struct in `Abyss.Core`, from `Abyss.Core`.

What one entity is called: a view of Bevy's `Name` where Bevy keeps it, which a system is given a row at a time, to compare without making a string.

```csharp
public readonly ref struct NameView
```

## Remarks

Read, never written: a system names an entity with [`SetName`](abyss.core.commandbuffer.md#setname). Good while the system that was given it runs, as a chunk's spans are.

## Properties

### Utf8

```csharp
public ReadOnlySpan<byte> Utf8 { get; }
```

The name, as UTF-8.

## Methods

### Is

```csharp
public bool Is(ReadOnlySpan<byte> name)
```

Whether it is `name`, compared as UTF-8: `name.Is("Captain"u8)`.

**Parameters**

- `name`

### Is

```csharp
public bool Is(ReadOnlySpan<char> name)
```

Whether it is `name`, exactly: `name.Is("Captain")`. Makes no string.

**Parameters**

- `name`

### ToString

```csharp
public override string ToString()
```

The name as a string, made for the asking.
