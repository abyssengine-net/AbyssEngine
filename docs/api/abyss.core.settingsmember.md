# SettingsMember

Record in `Abyss.Core`, from `Abyss.Core`.

One member of settings that are a class, described for an editor and a pack to read and write it without the class: its name, what it holds, and what its attributes say of showing it.

```csharp
public record SettingsMember
```

## Constructors

### SettingsMember

```csharp
public SettingsMember(string Name, SettingsValueKind Kind, bool IsList, bool Nullable)
```

One member of settings that are a class, described for an editor and a pack to read and write it without the class: its name, what it holds, and what its attributes say of showing it.

**Parameters**

- `Name`: The member's name, which its file keeps it by.
- `Kind`: What one value of it is.
- `IsList`: Whether it holds a list of those, kept as a JSON array.
- `Nullable`: Whether it may hold null: its text, its object or its list.

## Properties

### Name

```csharp
public string Name { get; init; }
```

The member's name, which its file keeps it by.

### Kind

```csharp
public SettingsValueKind Kind { get; init; }
```

What one value of it is.

### IsList

```csharp
public bool IsList { get; init; }
```

Whether it holds a list of those, kept as a JSON array.

### Nullable

```csharp
public bool Nullable { get; init; }
```

Whether it may hold null: its text, its object or its list.

### Choices

```csharp
public IReadOnlyList<string> Choices { get; init; }
```

An enum's names, in the order it declares them; empty for any other kind.

### Flags

```csharp
public bool Flags { get; init; }
```

Whether its enum is `[Flags]`: a value is any of [`SettingsMember.Choices`](abyss.core.settingsmember.md#choices) together, kept as their names between commas.

### FormerChoices

```csharp
public IReadOnlyDictionary<string, string> FormerChoices { get; init; }
```

The names its enum's members had ([`FormerlySerializedAsAttribute`](abyss.core.formerlyserializedasattribute.md) on each), each to the name it has now, which a file written before the rename holds; empty for none.

### Object

```csharp
public SettingsShape? Object { get; init; }
```

The members of the class it holds, for [`SettingsValueKind.Object`](abyss.core.settingsvaluekind.md); null for any other kind.

### Tooltip

```csharp
public string? Tooltip { get; init; }
```

What [`TooltipAttribute`](abyss.core.tooltipattribute.md) says of it, or null.

### Minimum

```csharp
public double? Minimum { get; init; }
```

The least a number of it may be, from [`RangeAttribute`](abyss.core.rangeattribute.md); null for no bound.

### Maximum

```csharp
public double? Maximum { get; init; }
```

The most a number of it may be, from [`RangeAttribute`](abyss.core.rangeattribute.md); null for no bound.

### Hidden

```csharp
public bool Hidden { get; init; }
```

Whether [`HideInInspectorAttribute`](abyss.core.hideininspectorattribute.md) keeps it off the page: kept in its file all the same.

### FormerNames

```csharp
public IReadOnlyList<string> FormerNames { get; init; }
```

The names it was kept by before, from [`FormerlySerializedAsAttribute`](abyss.core.formerlyserializedasattribute.md), tried after its own.

### Required

```csharp
public bool Required { get; init; }
```

Whether [`RequiredAttribute`](abyss.core.requiredattribute.md) asks for it: text not blank, a class held, a list not empty.

### Unique

```csharp
public bool Unique { get; init; }
```

Whether [`UniqueAttribute`](abyss.core.uniqueattribute.md) keeps two items of a list from sharing it.

### Pattern

```csharp
public string? Pattern { get; init; }
```

The regular expression [`PatternAttribute`](abyss.core.patternattribute.md) holds its text to, or null.

### Keys

```csharp
public string? Keys { get; init; }
```

For a list that makes keys, the class of keys the game gets, from [`KeysAttribute`](abyss.core.keysattribute.md); null for any other.

### KeyName

```csharp
public bool KeyName { get; init; }
```

Whether [`KeyNameAttribute`](abyss.core.keynameattribute.md) makes it what names each item's key: required, unique, and a name C\# can have.

### KeyOf

```csharp
public string? KeyOf { get; init; }
```

For [`SettingsValueKind.Key`](abyss.core.settingsvaluekind.md), the class of keys it is one of, which the list marked [`KeysAttribute`](abyss.core.keysattribute.md) with that name makes - `Rewards` - and so must name an item of that list; null for any other kind.
