# LayerSettings

Class in `Abyss.Core`, from `Abyss.Core`.

A project's 32 layers by name: `settings/layers.json` beside the game's assets, which Project Settings' Layers page lays out. An entity is on one of them ([`World.SetLayer`](abyss.core.world.md#setlayer)), Default unless it says otherwise, and a camera draws those its culling mask has ([`World.SetCullingMask`](abyss.core.world.md#setcullingmask)).

```csharp
public sealed class LayerSettings
```

## Remarks

**Layer 0 is Default**, always and by that name; the other 31 are the project's to name, and one with no name is there all the same, unnamed. Two layers are never called the same, whatever their letters' case.

**A game's code names a layer by a constant the build writes** — `Layers.Player`, the layer's number — so a layer renamed or taken away is a compile error, not a name looked for and not found as the game plays; [`LayerSettings.CodeNames`](abyss.core.layersettings.md#codenames) says what each is called.

## Constructors

### LayerSettings

```csharp
public LayerSettings()
```

A project's layers before it names any: Default, and 31 unnamed.

## Methods

### NameOf

```csharp
public string? NameOf(int layer)
```

What layer `layer` is called; null for one not named.

**Parameters**

- `layer`

**Exceptions**

- `ArgumentOutOfRangeException`: The number is not one of the 32.

### IndexOf

```csharp
public int IndexOf(string name)
```

The number of the layer called `name`, whatever its letters' case; -1 for none.

**Parameters**

- `name`

### Named

```csharp
public IEnumerable<(int Layer, string Name)> Named()
```

Each named layer's number and name, Default first.

### CodeNames

```csharp
public IReadOnlyList<(int Layer, string Code)> CodeNames()
```

What a game's code calls each named layer: `Default`, `Player`; see [`LayerSettings`](abyss.core.layersettings.md).

### WhyNot

```csharp
public string? WhyNot(int layer, string name)
```

Why layer `layer` cannot be called `name`: Default is Default, a name is no longer than [`LayerSettings.LongestName`](abyss.core.layersettings.md#longestname) and has a letter or a digit in it, and two layers are not called the same; null where it can. An empty name leaves the layer unnamed.

**Parameters**

- `layer`
- `name`

**Exceptions**

- `ArgumentOutOfRangeException`: The number is not one of the 32.

### Rename

```csharp
public bool Rename(int layer, string name)
```

Calls layer `layer` `name`, trimmed; an empty name leaves it unnamed.

**Parameters**

- `layer`
- `name`

**Returns** Whether that changed it.

**Exceptions**

- `ArgumentException`: It cannot be called that ([`LayerSettings.WhyNot`](abyss.core.layersettings.md#whynot)).

### FileIn

```csharp
public static string FileIn(string game)
```

Where a game keeps it: `settings/layers.json` in its folder.

**Parameters**

- `game`

### Read

```csharp
public static LayerSettings Read(string game)
```

A game's layers; Default alone for one with no `layers.json`.

**Parameters**

- `game`

**Exceptions**

- `FormatException`: The file is not layers this build reads, saying why.
- `IOException`: The file is there and cannot be read.

### Parse

```csharp
public static LayerSettings Parse(string json)
```

Layers from their text: `{"abyssLayers": 1, "layers": [{"layer": 8, "name": "Player"}]}`.

**Parameters**

- `json`

**Exceptions**

- `FormatException`: It is not layers this build reads, saying why.

### ToJson

```csharp
public string ToJson()
```

The layers as their file holds them, the named ones but Default, in order.

### Write

```csharp
public void Write(string game)
```

Writes the layers into a game's folder.

**Parameters**

- `game`

### Copy

```csharp
public LayerSettings Copy()
```

A copy, to change without changing this.

## Constants

### Count

```csharp
public const int Count = 32
```

How many layers a project has.

### Default

```csharp
public const int Default = 0
```

The layer an entity is on unless it says otherwise, and what it is called.

### DefaultName

```csharp
public const string DefaultName = "Default"
```

What layer 0 is called.

### FileName

```csharp
public const string FileName = "layers.json"
```

The file, under the game's settings folder.

### PathName

```csharp
public const string PathName = "settings/layers.json"
```

What it is called in a game's folder and in its pack: `settings/layers.json`.

### CurrentVersion

```csharp
public const int CurrentVersion = 1
```

The version of the file this build writes, and the newest it reads.

### LongestName

```csharp
public const int LongestName = 64
```

The longest a layer's name may be.
