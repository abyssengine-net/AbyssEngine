# MultiplayerSettings

Class in `Abyss.Core`, from `Abyss.Core`.

How the editor plays a networked game: `settings/multiplayer.json` beside its assets, edited on Project Settings' Multiplayer page, with how many players Play plays with and whether they connect by themselves.

```csharp
public sealed class MultiplayerSettings
```

## Remarks

With more than one player, Play opens a window of the game for each player besides the editor's, each a copy of it running on its own, and Stop closes them. Connected automatically, the editor's Play hosts and every other window joins it, before the game's code runs; otherwise the game's own code hosts and joins, as from a menu. It is the editor's alone: a built game never reads it.

## Properties

### PlayersInPlay

```csharp
public int PlayersInPlay { get; set; }
```

How many players Play plays with: the editor's own and a window for each other; 1 for the editor's alone.

### ConnectAutomatically

```csharp
public bool ConnectAutomatically { get; set; }
```

Whether, with more than one player, the editor's Play hosts by itself and every other window joins it.

## Methods

### FileIn

```csharp
public static string FileIn(string game)
```

Where a game keeps it: `settings/multiplayer.json` in its folder.

**Parameters**

- `game`

### Read

```csharp
public static MultiplayerSettings Read(string game)
```

A game's settings; the defaults for one with no `multiplayer.json`.

**Parameters**

- `game`

**Exceptions**

- `FormatException`: The file is not settings this build reads, saying why.
- `IOException`: The file is there and cannot be read.

### Parse

```csharp
public static MultiplayerSettings Parse(string json)
```

Settings from their text, a number of players held to 1 to [`MultiplayerSettings.MostPlayers`](abyss.core.multiplayersettings.md#mostplayers).

**Parameters**

- `json`

**Exceptions**

- `FormatException`: It is not settings this build reads, saying why.

### ToJson

```csharp
public string ToJson()
```

The settings as their file holds them.

### Write

```csharp
public void Write(string game)
```

Writes the settings into a game's folder.

**Parameters**

- `game`

### Copy

```csharp
public MultiplayerSettings Copy()
```

A copy, to change without changing this.

## Constants

### FileName

```csharp
public const string FileName = "multiplayer.json"
```

The file, under the game's settings folder.

### PathName

```csharp
public const string PathName = "settings/multiplayer.json"
```

What it is called in a game's folder: `settings/multiplayer.json`.

### CurrentVersion

```csharp
public const int CurrentVersion = 1
```

The version of the file this build writes and reads.

### MostPlayers

```csharp
public const int MostPlayers = 4
```

The most players the editor plays with at once: its own and three windows beside it.
