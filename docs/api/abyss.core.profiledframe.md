# ProfiledFrame

Struct in `Abyss.Core`, from `Abyss.Core`.

A frame of the main thread's as the engine timed it, for the editor's Profiler: its number, when it started and how long it took — to the next one's start — and of that how long each of Bevy's main schedules took, and how long the host's frame and its fixed steps took within them. Times in nanoseconds, from when recording started.

```csharp
public readonly struct ProfiledFrame
```

## Remarks

Laid out as `abyss_core::profile::ProfiledFrame` is.

## Fields

### Frame

```csharp
public readonly ulong Frame
```

Its number: Bevy's frame count as it started.

### StartedNs

```csharp
public readonly ulong StartedNs
```

When it started.

### TotalNs

```csharp
public readonly ulong TotalNs
```

How long it took, to the next frame's start.

### HostNs

```csharp
public readonly ulong HostNs
```

How long the host's frame took.

### FixedHostNs

```csharp
public readonly ulong FixedHostNs
```

How long the host's fixed steps took, together.

### FixedSteps

```csharp
public readonly uint FixedSteps
```

How many fixed steps it took.

### StageCount

```csharp
public readonly uint StageCount
```

How many of [`ProfiledFrame.StagesNs`](abyss.core.profiledframe.md#stagesns) are its schedules'.

### StagesNs

```csharp
public readonly ProfileStages StagesNs
```

How long each main schedule took, in [`World.ProfilePartName`](abyss.core.world.md#profilepartname)'s order.

## Constants

### MaxStages

```csharp
public const int MaxStages = 16
```

How many main schedules a frame times each of; any after them are timed as the last.
