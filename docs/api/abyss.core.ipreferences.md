# IPreferences

Interface in `Abyss.Core`, from `Abyss.Core`.

A class marked [`PreferencesAttribute`](abyss.core.preferencesattribute.md) with a name: kept as a file of its own.

```csharp
public interface IPreferences : IPreferencesData
```

## Properties

### PreferencesName

```csharp
string PreferencesName { get; }
```

The file's name, without `.json`.

### PreferencesProtected

```csharp
bool PreferencesProtected { get; }
```

Whether it is kept protected: [`PreferencesAttribute.Protected`](abyss.core.preferencesattribute.md#protected).
