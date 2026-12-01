# Log

Class in `Abyss.Core`, from `Abyss.Core`.

The engine's log: what Bevy, its libraries, the editor and the game have logged.

```csharp
public static class Log
```

## Remarks

There is one stream, the engine's. A message written here goes where Bevy's go: into the log the engine keeps, which the editor's Logs panel reads, and to standard error in Bevy's line format, so a game run from a terminal prints what it showed in the editor, and both kinds of message arrive in order. Safe from any thread, including parallel systems; it needs no [`World`](abyss.core.world.md), since the engine keeps the log for the whole process.

## Properties

### Latest

```csharp
public static long Latest { get; }
```

The sequence number of the newest entry, or zero while there is none.

## Methods

### Info

```csharp
public static void Info(string message)
```

Says something worth knowing, as the game.

**Parameters**

- `message`

### Warning

```csharp
public static void Warning(string message)
```

Says something that is probably not what was meant, as the game.

**Parameters**

- `message`

### Error

```csharp
public static void Error(string message)
```

Says something failed, as the game.

**Parameters**

- `message`

### Info

```csharp
public static void Info(ref LogTextHandler message)
```

Says something worth knowing, as the game, written from an interpolated string without making one: `Log.Info($"Score: {score}")`.

**Parameters**

- `message`

### Warning

```csharp
public static void Warning(ref LogTextHandler message)
```

Says something that is probably not what was meant, as the game, written from an interpolated string without making one.

**Parameters**

- `message`

### Error

```csharp
public static void Error(ref LogTextHandler message)
```

Says something failed, as the game, written from an interpolated string without making one.

**Parameters**

- `message`

### Write

```csharp
public static void Write(LogSeverity severity, string source, ref LogTextHandler message)
```

Says something as `source`, written from an interpolated string without making one.

**Parameters**

- `severity`: How serious it is.
- `source`: Who is speaking, as [`Log.Write`](abyss.core.log.md#write-1) takes it.
- `message`: What to say, written by the compiler from `$"..."`.

**Exceptions**

- `ArgumentOutOfRangeException`: `severity` is not one of the three.

### Write

```csharp
public static void Write(LogSeverity severity, string source, string message)
```

Says something as `source`.

**Parameters**

- `severity`: How serious it is.
- `source`: Who is speaking - `editor`, `schedule`, a subsystem of a game's. Kept with the message, and matched by `RUST_LOG` the way a Rust module path is.
- `message`: What to say. Anything a string can hold, lines and all.

**Exceptions**

- `ArgumentOutOfRangeException`: `severity` is not one of the three.

## Constants

### Game

```csharp
public const string Game = "game"
```

The source a script's message is written under.
