# ComponentMove

Class in `Abyss.Core`, from `Abyss.Core`.

What moving a component's values onto another did; see [`World.MoveComponent`](abyss.core.world.md#movecomponent).

```csharp
public sealed class ComponentMove
```

## Remarks

Where each value went is kept too, as an editor's undo history holds writes by component and offset, and [`ComponentMove.Find`](abyss.core.componentmove.md#find) moves those across.

## Properties

### From

```csharp
public ComponentId From { get; }
```

The component the values were on.

### To

```csharp
public ComponentId To { get; }
```

The component they are on now.

### FromName

```csharp
public string FromName { get; }
```

What [`ComponentMove.From`](abyss.core.componentmove.md#from) was called.

### ToName

```csharp
public string ToName { get; }
```

What [`ComponentMove.To`](abyss.core.componentmove.md#to) is called: [`ComponentMove.FromName`](abyss.core.componentmove.md#fromname) for a component built again, and another name for one renamed, which says it was called that ([`FormerlySerializedAsAttribute`](abyss.core.formerlyserializedasattribute.md)).

### Entities

```csharp
public int Entities { get; }
```

How many entities carried it.

### Dropped

```csharp
public IReadOnlyList<string> Dropped { get; }
```

The fields the first had and the second has not, by name: what the move lost.

### Converted

```csharp
public IReadOnlyList<string> Converted { get; }
```

The fields both have, of another kind now, by name: what the move converted.

### Renamed

```csharp
public IReadOnlyList<(string Was, string Now)> Renamed { get; }
```

The fields the second has under another name, by what they were called and what they are now: what the move found by a [`FormerlySerializedAsAttribute`](abyss.core.formerlyserializedasattribute.md).

### Lists

```csharp
public bool Lists { get; }
```

Whether both are lists, every item of which the move carried, in order.

## Methods

### Find

```csharp
public (int Offset, FieldKind Kind)? Find(int offset)
```

Where the value at an offset in the first component went in the second, and what kind it is there.

**Parameters**

- `offset`

**Returns** Null for an offset no value moved from: a field that was dropped, or no field's start.

Between two lists an offset is into the items, as [`WriteList`](abyss.core.world.md#writelist) takes it, and finds the same field of the same item.
