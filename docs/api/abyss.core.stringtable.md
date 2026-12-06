# StringTable

Class in `Abyss.Core`, from `Abyss.Core`.

A string table: a `.strings` file of a game's assets, its entries' strings in every language the game has, each entry with an identity it keeps. A built game carries each language's strings apart; see [`Pack`](abyss.core.stringtable.md#pack).

```csharp
public sealed class StringTable
```

## Remarks

The file is JSON: `abyssStrings`, its version; `nextId`, the identity the next entry made is given, so none is given twice; and `entries`, each by its name, with its `id`, its `text` in each language by its code, and for a string with a count, `plural`, the argument its forms are picked by, each language's text then being its forms by name:

```csharp
"Coins": { "id": 4, "plural": "count", "text": { "en": { "one": "{count} coin", "other": "{count} coins" } } }
```

## Properties

### NextId

```csharp
public uint NextId { get; private set; }
```

The identity the next entry made is given.

### Entries

```csharp
public List<StringEntry> Entries { get; }
```

Its entries, in the order the table lists them.

## Methods

### Is

```csharp
public static bool Is(string path)
```

Whether a path is a string table's.

**Parameters**

- `path`

### New

```csharp
public static string New()
```

A new table's text: no entries.

### IsKey

```csharp
public static bool IsKey(string key)
```

Whether a name is an entry's: a letter or `_`, then letters, digits and `_`, so code can name it as it is.

**Parameters**

- `key`

### ClassNames

```csharp
public static IReadOnlyDictionary<string, string> ClassNames(IEnumerable<string> paths)
```

The class each table's keys are in, by its path under the assets, as the build names them: its file's name as a word, `main menu` as `MainMenu`, a number after it where two tables have one name.

**Parameters**

- `paths`

### CodeOf

```csharp
public static string CodeOf(string tableClass, StringEntry entry, string? language)
```

How code names an entry of a table's class, as the build writes it: its key, `Strings.Menu.Play`, or for one with arguments its method, `Strings.Hud.Coins(count)`, by its text in `language`, the game's default (see [`StringEntry.Arguments`](abyss.core.stringentry.md#arguments)).

**Parameters**

- `tableClass`
- `entry`
- `language`

### Find

```csharp
public StringEntry? Find(string key)
```

The entry of a name, or null.

**Parameters**

- `key`

### FindId

```csharp
public StringEntry? FindId(uint id)
```

The entry of an identity, or null.

**Parameters**

- `id`

### Add

```csharp
public StringEntry Add(string key)
```

Makes an entry of a name at the table's end, given the next identity.

**Parameters**

- `key`

**Exceptions**

- `ArgumentException`: The name is no entry's, or another entry has it.

### Parse

```csharp
public static StringTable Parse(string json)
```

A table from its file's text.

**Parameters**

- `json`

**Exceptions**

- `FormatException`: It is not a string table this build reads, saying why.

### ToJson

```csharp
public string ToJson()
```

The table as its file holds it: its entries in order, each language's text by its code in code order.

### Pack

```csharp
public static byte[] Pack(string language, IEnumerable<(AssetGuid Table, StringTable Strings)> tables)
```

One language's strings of every table given, in the form the engine reads them: what a language's strings are handed to the engine as, and what a built game carries of each language.

**Parameters**

- `language`
- `tables`

## Constants

### Extension

```csharp
public const string Extension = ".strings"
```

A string table's file extension.

### CurrentVersion

```csharp
public const int CurrentVersion = 1
```

The version of the file this build writes and reads.

### Count

```csharp
public const string Count = "count"
```

The argument an entry's plural forms are picked by where it names none.
