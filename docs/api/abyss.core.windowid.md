# WindowId

Record struct in `Abyss.Core`, from `Abyss.Core`.

One of the engine's windows: the primary one, or one opened beside it.

```csharp
public readonly record struct WindowId
```

## Remarks

A number, as every id the engine hands out is: it means something only in the world that issued it while that window is open, and is never written to a file.

## Constructors

### WindowId

```csharp
public WindowId(ulong Value)
```

One of the engine's windows: the primary one, or one opened beside it.

**Parameters**

- `Value`: The engine's number for it. Zero is the primary window.

A number, as every id the engine hands out is: it means something only in the world that issued it while that window is open, and is never written to a file.

## Properties

### Value

```csharp
public ulong Value { get; init; }
```

The engine's number for it. Zero is the primary window.

### Primary

```csharp
public static WindowId Primary { get; }
```

The window the engine opened first, which the frame loop belongs to.

### IsPrimary

```csharp
public bool IsPrimary { get; }
```

Whether this is the primary window.
