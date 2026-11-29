# SharedText

Record struct in `Abyss.Core`, from `Abyss.Core`.

Text a component holds: a handle to an immutable string the engine keeps, so copies share it safely, as copies of a C\# `string` do.

```csharp
public readonly record struct SharedText
```

## Remarks

A component is plain data copied as bytes, so it cannot hold a `string`; it holds this instead. [`World.Text`](abyss.core.world.md#text) makes one, with equal strings sharing a handle, and [`World.TextOf`](abyss.core.world.md#textof) reads it. Changing a component's text means making another and storing it; the old one is released once nothing holds it.

A text lives while a component or list item holds it, and through the frame it was made in. A handle kept anywhere else (a class field, a static, a resource) does not hold it, and reads as gone once the text is released: keep the `string` there and make the text when it goes into a component. The build refuses a resource, animation event, project setting, data asset or window state holding one (`ABYSS041`). For short text of known size, a [`FixedText64`](abyss.core.fixedtext64.md) field holds the bytes in the component itself.

## Constructors

### SharedText

```csharp
public SharedText(ulong Handle)
```

Text a component holds: a handle to an immutable string the engine keeps, so copies share it safely, as copies of a C\# `string` do.

**Parameters**

- `Handle`: The engine's handle: zero for no text, which reads as empty.

A component is plain data copied as bytes, so it cannot hold a `string`; it holds this instead. [`World.Text`](abyss.core.world.md#text) makes one, with equal strings sharing a handle, and [`World.TextOf`](abyss.core.world.md#textof) reads it. Changing a component's text means making another and storing it; the old one is released once nothing holds it.

A text lives while a component or list item holds it, and through the frame it was made in. A handle kept anywhere else (a class field, a static, a resource) does not hold it, and reads as gone once the text is released: keep the `string` there and make the text when it goes into a component. The build refuses a resource, animation event, project setting, data asset or window state holding one (`ABYSS041`). For short text of known size, a [`FixedText64`](abyss.core.fixedtext64.md) field holds the bytes in the component itself.

## Properties

### Handle

```csharp
public ulong Handle { get; init; }
```

The engine's handle: zero for no text, which reads as empty.

### Empty

```csharp
public static SharedText Empty { get; }
```

No text: what a new component holds where nothing gives it one, and reads as empty.

### IsEmpty

```csharp
public bool IsEmpty { get; }
```

Whether it holds no text.
