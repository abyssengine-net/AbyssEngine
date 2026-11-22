# SessionLog

Class in `Abyss.Core`, from `Abyss.Core`.

Writes the log to a file for this run, and finds the earlier runs that didn't end normally. The editor and a built game begin a session when they start.

```csharp
public static class SessionLog
```

## Remarks

Each run's log is `<name>-<time it began>.log` in the folder given, and the newest few are kept. Warnings and errors are written right away, other lines within a second. A panic is written with its stack, and so is an exception that nothing catches, after [`SessionLog.CatchUnhandled`](abyss.core.sessionlog.md#catchunhandled). A frame that runs for 10 seconds is written as frozen, and the next run's [`SessionLog.Ended`](abyss.core.sessionlog.md#ended) says so.

## Properties

### Ended

```csharp
public static IReadOnlyList<EndedSession> Ended { get; }
```

The earlier runs that [`SessionLog.Begin`](abyss.core.sessionlog.md#begin) found hadn't ended normally, oldest first; empty before it.

### Path

```csharp
public static string? Path { get; }
```

The path of the session's log file, or null before [`SessionLog.Begin`](abyss.core.sessionlog.md#begin).

## Methods

### Begin

```csharp
public static IReadOnlyList<EndedSession> Begin(string folder, string name, string version, int keep = 5)
```

Begins the session in `folder`, naming its files `name` and writing `version` as the log's first line. Ends a session already begun in the process.

**Parameters**

- `folder`: The folder for the log and its marker, created if needed.
- `name`: The start of the files' names, such as `editor` or `player`.
- `version`: What is running, written as the log's first line.
- `keep`: How many log files of the name to keep.

**Returns** The earlier runs of the name that didn't end normally, oldest first. [`SessionLog.Ended`](abyss.core.sessionlog.md#ended) returns them too.

**Exceptions**

- `AbyssException`: The folder, the log or the marker couldn't be created.

### Flush

```csharp
public static void Flush()
```

Writes the lines the log holds back to its file now, before something that may end the process.

### End

```csharp
public static void End()
```

Ends the session normally: flushes its log and deletes its marker, so the next run doesn't report it.

### CatchUnhandled

```csharp
public static void CatchUnhandled(string source)
```

Writes each exception that nothing catches to the log and flushes it, before .NET ends the process, and each failed task that nothing awaited. Calls after the first do nothing.

**Parameters**

- `source`: The source the lines are written under, such as `editor` or `game`.

## Constants

### Keep

```csharp
public const int Keep = 5
```

How many log files of a name the folder keeps, the new one included.
