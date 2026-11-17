# IPreferencesData

Interface in `Abyss.Core`, from `Abyss.Core`.

What the source generator gives a class marked [`PreferencesAttribute`](abyss.core.preferencesattribute.md): how its members are written and read.

```csharp
public interface IPreferencesData
```

## Methods

### WritePreferences

```csharp
void WritePreferences(Utf8JsonWriter writer)
```

Writes its members into the object being written.

**Parameters**

- `writer`

### ReadPreferences

```csharp
void ReadPreferences(JsonElement element)
```

Reads its members from `element`, keeping what it starts with where that says nothing of one.

**Parameters**

- `element`
