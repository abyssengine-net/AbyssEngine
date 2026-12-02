# SettingsChecks

Class in `Abyss.Core`, from `Abyss.Core`.

What the attributes of settings that are a class ask of their values, checked: [`RequiredAttribute`](abyss.core.requiredattribute.md), [`UniqueAttribute`](abyss.core.uniqueattribute.md), [`PatternAttribute`](abyss.core.patternattribute.md) and [`RangeAttribute`](abyss.core.rangeattribute.md), each problem said where it is. Read from their description alone, so the editor and a pack check them without the class.

```csharp
public static class SettingsChecks
```

## Methods

### Check

```csharp
public static IReadOnlyList<SettingsProblem> Check(SettingsShape shape, JsonObject values, Func<string, IReadOnlyCollection<string>?>? keys = null)
```

The problems with `values`, every member's, in the order the class declares them.

**Parameters**

- `shape`: The class, described.
- `values`: Its values, as [`ProjectSettingsFile.ReadValues`](abyss.core.projectsettingsfile.md#readvalues) gives them.
- `keys`: The names of the keys of a class of keys, which a key must be one of: those of the list that makes them, or null where none does. None at all leaves a key that is named unchecked.

### KeyNames

```csharp
public static IReadOnlyList<string> KeyNames(SettingsMember list, JsonObject? values)
```

The names of the keys `list`, a list marked [`KeysAttribute`](abyss.core.keysattribute.md), makes of its settings' `values`: each item's member marked [`KeyNameAttribute`](abyss.core.keynameattribute.md), in the list's order, blank ones left out.

**Parameters**

- `list`
- `values`

### NamesKeys

```csharp
public static bool NamesKeys(SettingsShape shape)
```

Whether a member of `shape`, or of a class it holds, names a key: settings a change to another's list can make wrong, so checked again as any settings change.

**Parameters**

- `shape`
