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
