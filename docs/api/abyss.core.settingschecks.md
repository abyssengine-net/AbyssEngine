# SettingsChecks

Class in `Abyss.Core`, from `Abyss.Core`.

What the attributes of settings that are a class ask of their values, checked: [`RequiredAttribute`](abyss.core.requiredattribute.md), [`UniqueAttribute`](abyss.core.uniqueattribute.md), [`PatternAttribute`](abyss.core.patternattribute.md) and [`RangeAttribute`](abyss.core.rangeattribute.md), each problem said where it is. Read from their description alone, so the editor and a pack check them without the class.

```csharp
public static class SettingsChecks
```

## Methods

### Check

```csharp
public static IReadOnlyList<SettingsProblem> Check(SettingsShape shape, JsonObject values)
```

The problems with `values`, every member's, in the order the class declares them.

**Parameters**

- `shape`: The class, described.
- `values`: Its values, as [`ProjectSettingsFile.ReadValues`](abyss.core.projectsettingsfile.md#readvalues) gives them.
