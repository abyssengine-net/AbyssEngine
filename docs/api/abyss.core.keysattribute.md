# KeysAttribute

Class in `Abyss.Core`, from `Abyss.Core`.

Makes a list of a settings class into keys the game's code names: a class called `name` of the game's, with a key for each item, named as its [`KeyNameAttribute`](abyss.core.keynameattribute.md) member says, so a typo fails the build. Written again as the list changes in Project Settings.

```csharp
public sealed class KeysAttribute : Attribute
```

## Remarks

The items are a class of the project's with one text member marked [`KeyNameAttribute`](abyss.core.keynameattribute.md); `key` has a constructor that takes that name, and is what each key is. The code that reads the settings finds an item by its key's name.

## Constructors

### KeysAttribute

```csharp
public KeysAttribute(string name, Type key)
```

Makes a list of a settings class into keys the game's code names: a class called `name` of the game's, with a key for each item, named as its [`KeyNameAttribute`](abyss.core.keynameattribute.md) member says, so a typo fails the build. Written again as the list changes in Project Settings.

**Parameters**

- `name`: The class of keys the game gets: `Products`, so `Products.Gems100`.
- `key`: What each key is: a type with a constructor that takes its name.

The items are a class of the project's with one text member marked [`KeyNameAttribute`](abyss.core.keynameattribute.md); `key` has a constructor that takes that name, and is what each key is. The code that reads the settings finds an item by its key's name.

## Properties

### Name

```csharp
public string Name { get; }
```

The class of keys the game gets.

### Key

```csharp
public Type Key { get; }
```

What each key is.
