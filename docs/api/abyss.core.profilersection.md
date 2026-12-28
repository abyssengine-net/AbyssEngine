# ProfilerSection

Struct in `Abyss.Core`, from `Abyss.Core`.

A section of the game's code being timed for the Profiler, ended as it is disposed; see [`Profiler.Section`](abyss.core.profiler.md#section).

```csharp
public ref struct ProfilerSection
```

## Methods

### Dispose

```csharp
public void Dispose()
```

Ends the section, what ran since it started counted to it; any section opened in it and left open is let go.
