# BusEffectType

Record in `Abyss.Core`, from `Abyss.Core`.

A kind of bus effect, its names and its settings, as the engine describes it.

```csharp
public record BusEffectType
```

## Constructors

### BusEffectType

```csharp
public BusEffectType(BusEffectKind Kind, string Key, string Name, IReadOnlyList<BusEffectField> Fields)
```

A kind of bus effect, its names and its settings, as the engine describes it.

**Parameters**

- `Kind`: Which it is.
- `Key`: What `settings/audio.json` calls it: `lowPass`.
- `Name`: What the editor calls it: `Low Pass`.
- `Fields`: Its settings, in the order the inspector shows them.

## Properties

### Kind

```csharp
public BusEffectKind Kind { get; init; }
```

Which it is.

### Key

```csharp
public string Key { get; init; }
```

What `settings/audio.json` calls it: `lowPass`.

### Name

```csharp
public string Name { get; init; }
```

What the editor calls it: `Low Pass`.

### Fields

```csharp
public IReadOnlyList<BusEffectField> Fields { get; init; }
```

Its settings, in the order the inspector shows them.

## Methods

### IndexOf

```csharp
public int IndexOf(BusEffectValue value)
```

Where its setting `value` is among its fields, or -1 for one it has not.

**Parameters**

- `value`
