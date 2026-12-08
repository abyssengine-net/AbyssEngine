# Player

Class in `Abyss.Core`, from `Abyss.Core`.

The engine's startup for a game: the window, the game's pack, its components and plugins, and its build's first scene; what a built game runs, and what `dotnet run` runs from a game's folders.

```csharp
public static class Player
```

## Remarks

A game writes no `Main`: the source generator writes `AbyssGame` into it, with its components' registration, `Run` for its `Program`, and the `abyss_game_main` a built game's executable starts through (see `abyss-player`), both of which come here. It plays from the pack beside it ([`Pack.Main`](abyss.core.pack.md#main), or one named with `--pack`), else from its project's folders as the editor reads them ([`HomeOf`](abyss.core.player.md#homeof)), with models from the project's cache ([`Player.CacheOf`](abyss.core.player.md#cacheof)). Nothing is copied beside the game when it builds.

## Methods

### Run

```csharp
public static int Run(Assembly game, Action<World> register, IReadOnlyList<string> args)
```

Plays a game from where it is, and returns what it exits with.

**Parameters**

- `game`: The game's assembly, whose plugins it plays.
- `register`: Registers every component the game declares, before anything names one.
- `args`: The command line, without the program: `--pack` and a pack's path, to play from that pack; `--no-vsync`, to draw as fast as it can, as a game's speed is measured; `--headless`, to play with no window, renderer or sound, as a dedicated server ([`IsHeadless`](abyss.core.player.md#isheadless)).

### Run

```csharp
public static int Run(Assembly game, IReadOnlyList<Assembly> packages, Action<World> register, IReadOnlyList<string> args)
```

Plays a game with packages from where it is, and returns what it exits with.

**Parameters**

- `game`: The game's assembly, whose plugins it plays.
- `packages`: Its packages' assemblies, whose plugins it plays before the game's, each after the packages it needs.
- `register`: Registers every component the game and its packages declare, before anything names one.
- `args`: The command line, without the program: `--pack` and a pack's path, to play from that pack; `--no-vsync`, to draw as fast as it can, as a game's speed is measured; `--headless`, to play with no window, renderer or sound, as a dedicated server ([`IsHeadless`](abyss.core.player.md#isheadless)).

### CacheOf

```csharp
public static string CacheOf(Assembly game, string home)
```

Where a game played from its folders finds its models' imports: the project's cache, where the build says its project is ([`Player.ProjectKey`](abyss.core.player.md#projectkey), which a built game is not given); else a cache beside its folders.

**Parameters**

- `game`: The game's assembly.
- `home`: The folder beside the game.

### HomeOf

```csharp
public static string HomeOf(Assembly game, string beside, IReadOnlyList<string> args)
```

Where a game plays from: the folder beside it, where a pack to play is there (the one `--pack` names, or [`Pack.Main`](abyss.core.pack.md#main)), or a Mac app's `Contents/Resources` where the pack is there; else the folder of the project its build names ([`Player.ProjectKey`](abyss.core.player.md#projectkey), which a built game is not given), read in place as the editor reads it; else the folder beside it.

**Parameters**

- `game`: The game's assembly.
- `beside`: The folder beside the game.
- `args`: The command line, without the program.

### WindowFor

```csharp
public static WindowSetup WindowFor(string title, PlayerSettings player, IReadOnlyList<string> args)
```

The window a game opens: its title, and its Player's size, mode and resizing; synced to the display unless the command line says `--no-vsync`, for measuring a game's speed.

**Parameters**

- `title`
- `player`
- `args`

### IsHeadless

```csharp
public static bool IsHeadless(IReadOnlyList<string> args)
```

Whether the command line says `--headless`: the game played with no window, renderer or sound, as a dedicated server is run, and as a test runs it on a computer with no screen or GPU. Only on a computer, the one place a game is given a command line.

**Parameters**

- `args`: The command line, without the program.

### RunNative

```csharp
public static int RunNative(Assembly game, Action<World> register, int argc, nint argv)
```

Plays a game from a built game's executable, which hands over its command line as C strings, and returns what it exits with; what it throws is said in the log and ends it.

**Parameters**

- `game`: The game's assembly, whose plugins it plays.
- `register`: Registers every component the game declares.
- `argc`: How many arguments there are, the program's own path first.
- `argv`: The arguments: that many pointers to null-terminated UTF-8.

### RunNative

```csharp
public static int RunNative(Assembly game, IReadOnlyList<Assembly> packages, Action<World> register, int argc, nint argv)
```

Plays a game with packages from a built game's executable; see [`RunNative`](abyss.core.player.md#runnative).

**Parameters**

- `game`: The game's assembly, whose plugins it plays.
- `packages`: Its packages' assemblies, whose plugins it plays before the game's.
- `register`: Registers every component the game and its packages declare.
- `argc`: How many arguments there are, the program's own path first.
- `argv`: The arguments: that many pointers to null-terminated UTF-8.

### Plan

```csharp
public static PlayerStart Plan(string home, IReadOnlyList<string> args)
```

Where a game plays from, and its build's settings: the pack `--pack` names, or [`Pack.Main`](abyss.core.pack.md#main) beside it, with the settings it holds; or, with neither, the folders beside it, with `settings/build.json` there.

**Parameters**

- `home`: The folder beside the game.
- `args`: The command line, without the program.

**Exceptions**

- `FormatException`: The settings are not a build's this engine reads.

### InputIn

```csharp
public static (InputActions Actions, string? Problem) InputIn(string home)
```

The input actions of the game at `home`: its `settings/input.json`, the default ones where it has none, and the default ones and why where it cannot be read.

**Parameters**

- `home`

### UiIn

```csharp
public static (UiSettings Settings, string? Problem) UiIn(string home)
```

The interface's settings of the game at `home`: its `settings/ui.json`, the defaults where it has none, and the defaults and why where it cannot be read.

**Parameters**

- `home`

### TimeIn

```csharp
public static (TimeSettings Settings, string? Problem) TimeIn(string home)
```

The Time settings of the game at `home`: its `settings/time.json`, the defaults where it has none, and the defaults and why where it cannot be read.

**Parameters**

- `home`

### LayersIn

```csharp
public static (LayerSettings Settings, string? Problem) LayersIn(string home)
```

The layers of the game at `home`: its `settings/layers.json`, Default alone where it has none, and Default alone and why where it cannot be read.

**Parameters**

- `home`

## Constants

### LogsFolder

```csharp
public const string LogsFolder = "logs"
```

The folder in the player's data folder that a built game's log files go in, one per run; see [`SessionLog`](abyss.core.sessionlog.md).

### ProjectKey

```csharp
public const string ProjectKey = "AbyssProject"
```

What a game's build calls the folder of its project, which a game played from its folders plays from, and finds its cache by.
