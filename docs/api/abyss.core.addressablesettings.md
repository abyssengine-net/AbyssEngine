# AddressableSettings

Class in `Abyss.Core`, from `Abyss.Core`.

A game's groups of addressable assets, each built into a pack of its own: `settings/addressables.json`.

```csharp
public sealed class AddressableSettings
```

## Remarks

**What is in a group is said by the asset**, in its sidecar or its folder's, as its address is ([`AssetAddress.Group`](abyss.core.assetaddress.md#group)), so moving the file keeps it in its group. This file holds the groups themselves, in the order Window ▸ Addressables lists them, so one with nothing in it yet is kept. [`AssetAddress.DefaultGroup`](abyss.core.assetaddress.md#defaultgroup) is always there and is never listed: what is in it goes into the game's main pack, [`Pack.Main`](abyss.core.pack.md#main), with the build's scenes.

**Each other group is a pack beside the main one**, named after it — `Level 2` is `level2.abypack` ([`PackNames`](abyss.core.addressablesettings.md#packnames)) — which a built game mounts as it starts; or, for one of [`AddressableSettings.AddOns`](abyss.core.addressablesettings.md#addons), a pack that does not ship with the game, built into a folder of its own for the game to attach later ([`AddOnList`](abyss.core.addonlist.md)).

## Properties

### Groups

```csharp
public List<string> Groups { get; }
```

The groups besides [`AssetAddress.DefaultGroup`](abyss.core.assetaddress.md#defaultgroup), in their order, each once.

### AddOns

```csharp
public HashSet<string> AddOns { get; }
```

The groups built into add-ons: packs that do not ship with the game, which it attaches once it has them — downloaded, put beside it by a store, or given — each among [`AddressableSettings.Groups`](abyss.core.addressablesettings.md#groups).

## Methods

### FileIn

```csharp
public static string FileIn(string game)
```

Where a game keeps them: `settings/addressables.json` in its folder.

**Parameters**

- `game`: The game's folder, the one its assets are in.

### Read

```csharp
public static AddressableSettings Read(string game)
```

A game's groups, from its folder; none for a game with no file.

**Parameters**

- `game`

**Exceptions**

- `FormatException`: The file is not groups this build reads.
- `IOException`: The file is there and cannot be read.

### Parse

```csharp
public static AddressableSettings Parse(string json)
```

Groups from their text.

**Parameters**

- `json`

**Exceptions**

- `FormatException`: It is not groups this build reads, saying why.

### GroupsOf

```csharp
public static IReadOnlyList<string> GroupsOf(string game, AssetDatabase database)
```

Every group of a game, in the order Window ▸ Addressables lists them: [`AssetAddress.DefaultGroup`](abyss.core.assetaddress.md#defaultgroup) first, then those its file lists, then any a file or folder names that it does not, by name.

**Parameters**

- `game`: The game's folder; empty for none, which lists only what the files name.
- `database`: Its assets, whose sidecars say what group each is in.

**Exceptions**

- `FormatException`: The game's file is not groups this build reads.

### Add

```csharp
public bool Add(string group)
```

Adds a group at the end, trimmed; nothing for one there already, the default, or nothing.

**Parameters**

- `group`

**Returns** Whether it was added.

### ToJson

```csharp
public string ToJson()
```

The groups as the words the file holds.

### Write

```csharp
public void Write(string game)
```

Writes them into a game's folder, making its settings folder if it has none.

**Parameters**

- `game`

**Exceptions**

- `IOException`: The file could not be written.

### PackNames

```csharp
public static IReadOnlyDictionary<string, string> PackNames(IEnumerable<string> groups)
```

What pack each group is built into: [`AssetAddress.DefaultGroup`](abyss.core.assetaddress.md#defaultgroup) the main pack, [`Pack.Main`](abyss.core.pack.md#main), and each other its name in lower case, its letters and digits alone — `Level 2` is `level2.abypack` — numbered where two would be one, or one would be the main pack's.

**Parameters**

- `groups`: The groups, the default among them or not, in their order.

## Constants

### FileName

```csharp
public const string FileName = "addressables.json"
```

The file, under [`BuildSettings.FolderName`](abyss.core.buildsettings.md#foldername).

### PathName

```csharp
public const string PathName = "settings/addressables.json"
```

What it is called in a game's folder: `settings/addressables.json`.

### CurrentVersion

```csharp
public const int CurrentVersion = 2
```

The version this build writes, and the newest it reads: 2 writes each group as an object, which says whether it is an add-on; 1 wrote names.
