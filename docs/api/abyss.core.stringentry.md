# StringEntry

Class in `Abyss.Core`, from `Abyss.Core`.

One entry of a string table: its name, its identity, and what it says in each language, a text, or for a string with a count, a text for each plural form of the language.

```csharp
public sealed class StringEntry
```

## Properties

### Key

```csharp
public string Key { get; set; }
```

Its name, which code names it by: `Play` in `Strings.Menu.Play`.

### Id

```csharp
public uint Id { get; }
```

Its identity in the table, given when it was made, kept through a rename, and never another entry's.

### Plural

```csharp
public string? Plural { get; set; }
```

The argument its plural forms are picked by, `count` unless it says another; null for an entry with one text a language.

### Note

```csharp
public string? Note { get; set; }
```

What a translator is told of it - "Main menu button, 12 letters at most" - kept in the table and its spreadsheets, never in a build; null for none.

### Texts

```csharp
public Dictionary<string, string> Texts { get; }
```

Each language's text, by its code, for an entry with one text a language.

### Forms

```csharp
public Dictionary<string, SortedDictionary<PluralCategory, string>> Forms { get; }
```

Each language's text for each plural form, by its code, for an entry with plural forms.

## Methods

### Has

```csharp
public bool Has(string language)
```

Whether it says anything in a language: a text, or a form.

**Parameters**

- `language`

### Arguments

```csharp
public IReadOnlyList<string> Arguments(string? language)
```

The arguments code fills it in with, by name, as the build writes its method, `Strings.Hud.Coins(count)`: those its text in `language`, the game's default, names in braces, in their order, its [`StringEntry.Plural`](abyss.core.stringentry.md#plural) first where no text names it; every language's where that one has no text of it, or none is given.

**Parameters**

- `language`
