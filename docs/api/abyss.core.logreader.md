# LogReader

Class in `Abyss.Core`, from `Abyss.Core`.

Reads the engine's log from its own position, returning what was logged since.

```csharp
public sealed class LogReader
```

## Remarks

Reading removes nothing: any number of readers (the editor's Logs panel, a test) walk the same log at their own pace, so none misses a message another read first. The engine keeps a few thousand entries, and a reader that falls further behind finds the oldest gone and is told how many ([`LogReader.Missed`](abyss.core.logreader.md#missed)). One reader per thread.

## Constructors

### LogReader

```csharp
public LogReader()
```

A reader from the oldest entry the engine still holds.

Which is what a log panel opened after the engine started wants: whatever Bevy said while the window was opening is still there to read.

## Properties

### Position

```csharp
public long Position { get; private set; }
```

The sequence number of the last entry read, or of where the reader started.

### Missed

```csharp
public long Missed { get; private set; }
```

How many entries the engine let go of before this reader reached them.

## Methods

### FromNow

```csharp
public static LogReader FromNow()
```

A reader that sees only what is said from now on.

### Read

```csharp
public int Read(ICollection<LogEntry> into, int limit = 2147483647)
```

Reads what has been said since the last read, oldest first.

**Parameters**

- `into`: Where to put what was read.
- `limit`: The most to read in one go.

**Returns** How many were read.
