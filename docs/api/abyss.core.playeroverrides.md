# PlayerOverrides

Class in `Abyss.Core`, from `Abyss.Core`.

What a build profile builds of Player otherwise ([`BuildProfile.Player`](abyss.core.buildprofile.md#player)): only the fields it sets, each by its place in `settings/player.json` - `product`, `android.package`, `window.width` - and valued as that file writes it. Every other field is Player's.

```csharp
public sealed class PlayerOverrides
```

## Remarks

A field is one of the file's values, or an image - an object with a `path` - which goes over Player's whole; the objects around them are sections, gone into. Null for a field is none: no icon, a Description that follows the product's name again. In `settings/build.json` they are written nested as `player.json` nests them.

## Properties

### Count

```csharp
public int Count { get; }
```

How many fields it sets.

### Fields

```csharp
public IEnumerable<string> Fields { get; }
```

The fields it sets, by their places, in order.

## Methods

### Has

```csharp
public bool Has(string field)
```

Whether it sets `field`, or any field in the section it names: `windows` for a Windows icon's.

**Parameters**

- `field`

### TryGet

```csharp
public bool TryGet(string field, out JsonNode? value)
```

The value it gives a field, as `player.json` writes it, null for none; false where it sets none.

**Parameters**

- `field`
- `value`

### Set

```csharp
public void Set(string field, JsonNode? value)
```

Sets a field to a value as `player.json` writes it, null for none: `("product", "Sky Hop Demo")`.

**Parameters**

- `field`
- `value`

**Exceptions**

- `ArgumentException`: `field` is no place: empty, or a part between dots empty.

### Remove

```csharp
public int Remove(string field)
```

Takes out a field, or every field in the section it names, leaving them Player's.

**Parameters**

- `field`

**Returns** How many it took out.

### Take

```csharp
public IReadOnlyList<string> Take(PlayerSettings before, PlayerSettings after)
```

Sets every field `after` has otherwise than `before`: what a change made to a profile's Player is kept as.

**Parameters**

- `before`
- `after`

**Returns** The fields it set.

### Copy

```csharp
public PlayerOverrides Copy()
```

A copy, to change without changing this.
