# ISystemTimings

Interface in `Abyss.Core`, from `Abyss.Core`.

What a profiler is told of each system's run while it is a schedule's [`Schedule.Timings`](abyss.core.schedule.md#timings): told after every run, on the thread that ran the system - a schedule run in parallel calls it from several at once.

```csharp
public interface ISystemTimings
```

## Methods

### Ran

```csharp
void Ran(in SystemTiming timing)
```

Told after a system ran.

**Parameters**

- `timing`: The run.
