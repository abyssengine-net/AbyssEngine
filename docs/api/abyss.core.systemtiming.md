# SystemTiming

Record struct in `Abyss.Core`, from `Abyss.Core`.

A system's run, as a profiler is told it; see [`ISystemTimings`](abyss.core.isystemtimings.md).

```csharp
public readonly record struct SystemTiming
```

## Constructors

### SystemTiming

```csharp
public SystemTiming(string System, Type? Plugin, bool Fixed, long Ticks, long Allocated)
```

A system's run, as a profiler is told it; see [`ISystemTimings`](abyss.core.isystemtimings.md).

**Parameters**

- `System`: Its name; [`SystemTiming.CommandsApplied`](abyss.core.systemtiming.md#commandsapplied) for the systems' commands, applied after they all ran.
- `Plugin`: The plugin that added it, or null for one no plugin did, and for the commands.
- `Fixed`: Whether it ran in a fixed step.
- `Ticks`: How long it took, in `Stopwatch` ticks: its query and resources taken and given back with it.
- `Allocated`: How many bytes of C\#'s heap it allocated, on its thread.

## Properties

### System

```csharp
public string System { get; init; }
```

Its name; [`SystemTiming.CommandsApplied`](abyss.core.systemtiming.md#commandsapplied) for the systems' commands, applied after they all ran.

### Plugin

```csharp
public Type? Plugin { get; init; }
```

The plugin that added it, or null for one no plugin did, and for the commands.

### Fixed

```csharp
public bool Fixed { get; init; }
```

Whether it ran in a fixed step.

### Ticks

```csharp
public long Ticks { get; init; }
```

How long it took, in `Stopwatch` ticks: its query and resources taken and given back with it.

### Allocated

```csharp
public long Allocated { get; init; }
```

How many bytes of C\#'s heap it allocated, on its thread.

## Constants

### CommandsApplied

```csharp
public const string CommandsApplied = "Commands applied"
```

What the systems' commands are called, applied after they all ran.
