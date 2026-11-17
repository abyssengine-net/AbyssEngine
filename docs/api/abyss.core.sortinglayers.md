# SortingLayers

Class in `Abyss.Core`, from `Abyss.Core`.

A game's sorting layers, in the order they are drawn, and what decides between two sprites of one layer and one order: `settings/sorting.json` beside the game's assets, which Project Settings' Layers page lays out.

```csharp
public sealed class SortingLayers
```

## Remarks

**Default first**, always there and always called Default. Every sprite on a layer further down the list is drawn over every sprite on one above it, and on one layer, a sprite of a higher Order in Layer over one of a lower. A sprite keeps its layer by an identity, which stays with the layer as it is renamed and moved; code finds a layer by name ([`World.SortingLayerNamed`](abyss.core.world.md#sortinglayernamed)).

A game with no `sorting.json` has Default alone, sorted on Z. The engine checks a list as this does, so one this reads is one it sorts by (`abyss_core::sprite::SortingLayers`).

**An identity is never given twice**: the file keeps the next one, so a layer added after one was removed is not the one an old sprite names. That sprite is drawn on Default, and the log says so.

## Constructors

### SortingLayers

```csharp
public SortingLayers()
```

Default alone, sorted on Z: the layers of a game that has said nothing of them.

## Properties

### Layers

```csharp
public IReadOnlyList<SortingLayer> Layers { get; }
```

Its layers, in the order they are drawn, Default first.

### Axis

```csharp
public SortAxis Axis { get; set; }
```

What decides between two sprites of one layer and one order.

## Methods

### FileIn

```csharp
public static string FileIn(string game)
```

Where a game keeps it: `settings/sorting.json` in its folder.

**Parameters**

- `game`

### Read

```csharp
public static SortingLayers Read(string game)
```

A game's sorting layers; Default alone for one with no `sorting.json`.

**Parameters**

- `game`

**Exceptions**

- `FormatException`: The file is not a list this build reads, saying why.
- `IOException`: The file is there and cannot be read.

### Parse

```csharp
public static SortingLayers Parse(string json)
```

A list from its text.

**Parameters**

- `json`

**Exceptions**

- `FormatException`: It is not a list this build reads, saying why.

### ToJson

```csharp
public string ToJson()
```

The list as its file holds it, which the engine reads as it is.

### Write

```csharp
public void Write(string game)
```

Writes the list into a game's folder.

**Parameters**

- `game`

### Copy

```csharp
public SortingLayers Copy()
```

A copy, to change without changing this.

### Find

```csharp
public SortingLayer? Find(uint id)
```

The layer of identity `id`, or null.

**Parameters**

- `id`

### Named

```csharp
public SortingLayer? Named(string name)
```

The layer called `name`, or null; names are matched as they are written.

**Parameters**

- `name`

### Add

```csharp
public SortingLayer Add()
```

Adds a layer after the others, drawn over them: [`SortingLayers.NewLayerName`](abyss.core.sortinglayers.md#newlayername), or that and the first number after it no layer is called, under an identity no layer of the list has had.

**Returns** The layer added.

### Remove

```csharp
public bool Remove(uint id)
```

Takes a layer away — never Default; a sprite on it is drawn on Default.

**Parameters**

- `id`

**Returns** Whether there was such a layer to take away.

### Rename

```csharp
public string? Rename(uint id, string name)
```

Calls a layer `name`, trimmed, and the first number after it no other layer is called where one is called that; a name of nothing but spaces leaves it as it was, and so does Default's, which is always Default.

**Parameters**

- `id`
- `name`

**Returns** What it is called now, or null for a layer there is not.

### Move

```csharp
public bool Move(uint id, int to)
```

Moves a layer to `to` in the list, drawn over those before it there; never Default, and never above it, which stays first.

**Parameters**

- `id`
- `to`

**Returns** Whether it moved.

## Constants

### FileName

```csharp
public const string FileName = "sorting.json"
```

The file, under the game's settings folder.

### PathName

```csharp
public const string PathName = "settings/sorting.json"
```

What it is called in a game's folder and in its pack: `settings/sorting.json`.

### CurrentVersion

```csharp
public const int CurrentVersion = 1
```

The version of the file this build writes, and the newest it reads.

### Default

```csharp
public const uint Default = 0
```

Default's identity.

### DefaultName

```csharp
public const string DefaultName = "Default"
```

Default's name.

### NewLayerName

```csharp
public const string NewLayerName = "New Layer"
```

What a layer added is called, a number after it where that is taken.
