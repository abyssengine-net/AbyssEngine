# LocalizedText

Struct in `Abyss.Core`, from `Abyss.Core`.

One of a game's strings with its arguments: what the build writes a method of for each entry whose text has arguments, taking each by name, `Strings.Hud.Coins(coins)`, so a wrong, missing or extra argument is a build error where code gives it. Shown with [`Localization.Text`](abyss.core.localization.md#text-1) and [`UiElement.Localize`](abyss.core.uielement.md#localize-1).

```csharp
public readonly struct LocalizedText
```

## Remarks

Its arguments are held in it, not in an array, so making one every frame makes nothing to collect.

## Example

```csharp
Coins.Localize(Strings.Hud.Coins(coins));
Label.Text = world.Localization.Text(Strings.Hud.Gold(gold, nextReward - DateTime.Now));
```

## Constructors

### LocalizedText

```csharp
public LocalizedText(StringKey key, params ReadOnlySpan<LocalizedArgument> arguments)
```

A string and its arguments.

**Parameters**

- `key`
- `arguments`

**Exceptions**

- `ArgumentException`: It is given more than [`LocalizedText.MostArguments`](abyss.core.localizedtext.md#mostarguments).

## Properties

### Key

```csharp
public StringKey Key { get; }
```

The string.

### Arguments

```csharp
public ReadOnlySpan<LocalizedArgument> Arguments { get; }
```

What it is filled in with.

## Methods

### ToString

```csharp
public override string ToString()
```

The string's name.

## Constants

### MostArguments

```csharp
public const int MostArguments = 8
```

The most arguments one holds. An entry with more is a key, filled in with [`Format`](abyss.core.localization.md#format-1) and its arguments' names.
